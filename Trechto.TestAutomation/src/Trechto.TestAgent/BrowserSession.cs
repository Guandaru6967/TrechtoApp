using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using Trechto.TestContracts;

namespace Trechto.TestAgent;

public sealed class BrowserSession : IAsyncDisposable
{
    private readonly BrowserOptions _options;
    private readonly string _deviceId;
    private readonly string _controllerUrl;
    private static readonly HttpClient ConnectivityProbeClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly SemaphoreSlim _browserLock = new(1, 1);
    private readonly SemaphoreSlim _commandLock = new(1, 1);
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;
    private IPage? _page;
    private readonly Queue<string> _consoleLog = new();
    private readonly Queue<string> _pageErrors = new();
    private readonly Queue<string> _failedRequests = new();
    private readonly object _logLock = new();

    public BrowserSession(BrowserOptions options, string deviceId, string controllerUrl)
    {
        _options = options;
        _deviceId = deviceId;
        _controllerUrl = (controllerUrl ?? string.Empty).TrimEnd('/');
        Directory.CreateDirectory(Path.GetFullPath(options.ArtifactsDirectory));
    }

    private async Task<(bool Success, string Actual, string Error)> WaitForRecordingStatusAsync(BrowserStep step)
    {
        var waitSeconds = Math.Clamp(step.WaitSeconds <= 0 ? 600 : step.WaitSeconds, 5, 600);
        var availableSelector = step.Selector?.Trim() ?? "";
        var unavailableSelector = step.Value?.Trim() ?? "";
        var deadline = DateTimeOffset.UtcNow.AddSeconds(waitSeconds);

        while (true)
        {
            var unavailableText = "";
            if (!string.IsNullOrWhiteSpace(unavailableSelector))
                unavailableText = await ReadVisibleTextAsync(unavailableSelector);
            if (string.IsNullOrWhiteSpace(unavailableText))
                unavailableText = await ReadBodyStatusAsync("unavailable");
            if (!string.IsNullOrWhiteSpace(unavailableText))
                return (false, "UNAVAILABLE — the student recording page explicitly displayed: " + Truncate(unavailableText.Trim(), 1000),
                    "The recording is unavailable. The app displayed the expected Unavailable state, but no playable recording was available for this student.");

            var availableText = "";
            if (!string.IsNullOrWhiteSpace(availableSelector))
                availableText = await ReadVisibleTextAsync(availableSelector);
            if (!string.IsNullOrWhiteSpace(availableText))
            {
                if (ContainsRecordingAvailability(availableText))
                    return (true, "AVAILABLE — recording status: " + Truncate(availableText.Trim(), 1000), "");
                if (!string.IsNullOrWhiteSpace(availableSelector) && !ContainsRecordingPending(availableText))
                    return (true, "AVAILABLE — student recording entry is visible: " + Truncate(availableText.Trim(), 1000), "");
            }
            else
            {
                var body = await ReadBodyStatusAsync(null);
                if (ContainsRecordingAvailability(body))
                    return (true, "AVAILABLE — recording status: " + Truncate(body.Trim(), 1000), "");
            }

            if (DateTimeOffset.UtcNow >= deadline)
                return (false, $"UNAVAILABLE — no recording status or recording entry was surfaced within {waitSeconds} seconds.",
                    $"The student recording page did not show an Available recording or an explicit Unavailable status within {waitSeconds} seconds. Add a recording-status selector to the application so the failed-recording state can be verified.");
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(5, Math.Max(1, (deadline - DateTimeOffset.UtcNow).TotalSeconds))));
        }
    }

    private async Task<string> ReadVisibleTextAsync(string selector)
    {
        try
        {
            var locator = _page!.Locator(selector).First;
            if (await locator.CountAsync() == 0 || !await locator.IsVisibleAsync()) return "";
            return await locator.InnerTextAsync(new LocatorInnerTextOptions { Timeout = 1000 });
        }
        catch (PlaywrightException) { return ""; }
    }

    private async Task<string> ReadBodyStatusAsync(string? status)
    {
        try
        {
            var body = await _page!.Locator("body").InnerTextAsync(new LocatorInnerTextOptions { Timeout = 2000 });
            if (status is null) return body;
            return body.Contains(status, StringComparison.OrdinalIgnoreCase) ? body : "";
        }
        catch (PlaywrightException) { return ""; }
    }

    private static bool ContainsRecordingAvailability(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(available|ready|complete|completed)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static bool ContainsRecordingPending(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(pending|processing|uploading|preparing|unavailable)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private async Task<JsonElement> GetOutboundRtpStatsAsync(string kind)
    {
        return await _page!.EvaluateAsync<JsonElement>("async kind => { const pcs=window.__trechtoTestPeerConnections||[]; const result=[]; for(let i=0;i<pcs.length;i++){const pc=pcs[i];try{const report=await pc.getStats();for(const s of report.values()){if(s.type==='outbound-rtp' && (s.kind||s.mediaType)===kind)result.push({peerIndex:i,connectionState:pc.connectionState,iceConnectionState:pc.iceConnectionState,kind:s.kind||s.mediaType,bytesSent:s.bytesSent||0,packetsSent:s.packetsSent||0,framesEncoded:s.framesEncoded||0,framesPerSecond:s.framesPerSecond||0,trackIdentifier:s.trackIdentifier||''});}}catch(error){result.push({peerIndex:i,error:String(error)});}}return {kind,peerConnectionCount:pcs.length,outbound:result,totalBytes:result.reduce((n,s)=>n+(s.bytesSent||0),0),totalPackets:result.reduce((n,s)=>n+(s.packetsSent||0),0)}; }", kind);
    }

    public async Task<AgentCommandResult> ExecuteAsync(AgentCommand command)
    {
        var result = new AgentCommandResult
        {
            CommandId = command.CommandId,
            DeviceId = _deviceId,
            ScenarioId = command.ScenarioId,
            MeetingId = command.MeetingId,
            StartedAtUtc = DateTimeOffset.UtcNow,
            Success = true
        };

        await _commandLock.WaitAsync();
        try
        {
            for (var i = 0; i < command.Steps.Count; i++)
            {
                var step = command.Steps[i];
                var stepResult = await ExecuteStepAsync(step, i + 1);
                result.Steps.Add(stepResult);
                if (!stepResult.Success)
                {
                    result.Success = false;
                    result.ErrorMessage = stepResult.ErrorMessage;
                    if (!step.ContinueOnFailure) break;
                }
            }
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.ToString();
        }
        finally
        {
            _commandLock.Release();
            result.CompletedAtUtc = DateTimeOffset.UtcNow;
        }
        return result;
    }

    private async Task<StepExecutionResult> ExecuteStepAsync(BrowserStep step, int stepNumber)
    {
        var result = new StepExecutionResult
        {
            StepNumber = stepNumber,
            Action = step.Action,
            Description = step.Description,
            Selector = step.Selector,
            Expected = step.Expected,
            StartedAtUtc = DateTimeOffset.UtcNow,
            Success = false
        };
        try
        {
            var action = step.Action.Trim().ToLowerInvariant();
            if (action != "wifi-cycle") await EnsurePageAsync();
            var timeoutMs = Math.Clamp(step.TimeoutSeconds, 1, 600) * 1000;
            switch (action)
            {
                case "navigate":
                    if (string.IsNullOrWhiteSpace(step.Url) && string.IsNullOrWhiteSpace(step.Value)) throw new InvalidOperationException("navigate needs url or value.");
                    var target = string.IsNullOrWhiteSpace(step.Url) ? step.Value : step.Url;
                    await _page!.GotoAsync(target, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = timeoutMs });
                    result.Actual = "Navigation completed to " + _page.Url;
                    break;
                case "reload":
                case "refresh":
                    var beforeReloadUrl = _page!.Url;
                    await _page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = timeoutMs });
                    result.Actual = $"Refreshed the current page. URL before: {beforeReloadUrl}; URL after: {_page.Url}.";
                    break;
                case "click":
                    await _page!.Locator(Required(step.Selector, "selector")).First.ClickAsync(new LocatorClickOptions { Timeout = timeoutMs });
                    result.Actual = "Clicked selector.";
                    break;
                case "fill":
                    await _page!.Locator(Required(step.Selector, "selector")).First.FillAsync(step.Value, new LocatorFillOptions { Timeout = timeoutMs });
                    result.Actual = $"Filled the control with {step.Value.Length} character(s).";
                    break;
                case "press":
                    await _page!.Locator(Required(step.Selector, "selector")).First.PressAsync(Required(step.Key, "key"), new LocatorPressOptions { Timeout = timeoutMs });
                    result.Actual = "Pressed key " + step.Key;
                    break;
                case "wait-for":
                case "assert-visible":
                    await _page!.Locator(Required(step.Selector, "selector")).First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });
                    result.Actual = "Element became visible.";
                    break;
                case "assert-hidden":
                    await _page!.Locator(Required(step.Selector, "selector")).First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = timeoutMs });
                    result.Actual = "Element is hidden or absent.";
                    break;
                case "assert-text":
                    var actualText = await _page!.Locator(Required(step.Selector, "selector")).First.InnerTextAsync(new LocatorInnerTextOptions { Timeout = timeoutMs });
                    var matches = step.MatchMode.Equals("exact", StringComparison.OrdinalIgnoreCase)
                        ? string.Equals(actualText.Trim(), step.Value.Trim(), StringComparison.Ordinal)
                        : actualText.Contains(step.Value, StringComparison.OrdinalIgnoreCase);
                    if (!matches) throw new InvalidOperationException($"Expected text '{step.Value}' using match mode '{step.MatchMode}', actual text was '{Truncate(actualText, 1000)}'.");
                    result.Actual = "Text assertion passed: " + Truncate(actualText.Trim(), 500);
                    break;
                case "wait-url-change":
                    var originalUrl = _page!.Url;
                    var urlDeadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
                    while (DateTimeOffset.UtcNow < urlDeadline && string.Equals(originalUrl, _page.Url, StringComparison.Ordinal)) await Task.Delay(250);
                    if (string.Equals(originalUrl, _page.Url, StringComparison.Ordinal)) throw new TimeoutException($"URL did not change from '{originalUrl}'.");
                    result.Actual = $"URL changed from '{originalUrl}' to '{_page.Url}'.";
                    break;
                case "assert-url-contains":
                    if (!_page!.Url.Contains(step.Value, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"Expected URL to contain '{step.Value}', actual URL is '{_page.Url}'.");
                    result.Actual = "Current URL: " + _page.Url;
                    break;
                case "wait":
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(step.WaitSeconds, 0, 1800)));
                    result.Actual = $"Waited {step.WaitSeconds} second(s).";
                    break;
                case "screenshot":
                    var screenshot = await CaptureScreenshotAsync(step.Description);
                    result.ScreenshotBase64 = Convert.ToBase64String(screenshot.Bytes);
                    result.ArtifactFileName = screenshot.FileName;
                    result.Actual = "Captured page screenshot: " + screenshot.FileName;
                    break;
                case "page-state":
                case "snapshot":
                    result.Diagnostics = await GetDiagnosticsAsync();
                    result.Actual = "Captured URL, page title, media-element state and recent browser errors.";
                    break;
                case "ensure-chat-open":
                    var chatToggleSelector = string.IsNullOrWhiteSpace(step.Selector) ? "button[title=\"Chat\"]" : step.Selector;
                    var chatInputSelector = string.IsNullOrWhiteSpace(step.Value) ? "input[placeholder=\"Enter  message...\"]" : step.Value;
                    var chatInput = _page!.Locator(chatInputSelector).First;
                    if (!await chatInput.IsVisibleAsync())
                    {
                        await _page.Locator(chatToggleSelector).First.ClickAsync(new LocatorClickOptions { Timeout = timeoutMs });
                        await chatInput.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = timeoutMs });
                    }
                    result.Actual = "Chat input is visible; the chat panel is open.";
                    break;
                case "ensure-mic-state":
                    result.Actual = await EnsureToggleStateAsync(Required(step.Selector, "selector"), step.Value, "svg rect[x=\"9\"][y=\"2\"]", markerMeansOn: true, timeoutMs);
                    break;
                case "ensure-camera-state":
                    result.Actual = await EnsureToggleStateAsync(Required(step.Selector, "selector"), step.Value, "svg rect", markerMeansOn: true, timeoutMs);
                    break;
                case "ensure-screen-share-state":
                    // The supplied RoomComponent markup renders a rectangle for the non-sharing icon and no rectangle while sharing.
                    result.Actual = await EnsureToggleStateAsync(Required(step.Selector, "selector"), step.Value, "svg rect", markerMeansOn: false, timeoutMs);
                    break;
                case "assert-video-rendering":
                    var selector = string.IsNullOrWhiteSpace(step.Selector) ? "video" : step.Selector;
                    var render = await _page!.EvaluateAsync<JsonElement>("selector => { const es=[...document.querySelectorAll(selector)]; const active=es.filter(e => e instanceof HTMLVideoElement && !e.paused && e.readyState >= 2 && e.videoWidth > 0 && e.videoHeight > 0); return { total: es.length, rendering: active.length, videos: es.map(e => ({id:e.id,paused:e.paused,readyState:e.readyState,width:e.videoWidth,height:e.videoHeight,currentTime:e.currentTime})) }; }", selector);
                    result.Actual = render.GetRawText();
                    if (!render.TryGetProperty("rendering", out var count) || count.GetInt32() == 0) throw new InvalidOperationException("No video element matching the selector was actively rendering frames. Diagnostic: " + render.GetRawText());
                    break;
                case "assert-audio-track-present":
                    var audio = await _page!.EvaluateAsync<JsonElement>("selector => { const es=[...document.querySelectorAll(selector)]; return { count:es.length, liveAudioTracks:es.reduce((n,e)=>n+(e.srcObject&&e.srcObject.getAudioTracks?e.srcObject.getAudioTracks().filter(t=>t.readyState==='live').length:0),0), items:es.map(e => ({id:e.id,paused:e.paused,readyState:e.readyState,currentTime:e.currentTime,tracks:e.srcObject && e.srcObject.getTracks ? e.srcObject.getTracks().map(t=>({kind:t.kind,enabled:t.enabled,readyState:t.readyState,muted:t.muted})) : []})) }; }", string.IsNullOrWhiteSpace(step.Selector) ? "audio" : step.Selector);
                    result.Actual = audio.GetRawText();
                    if (!audio.TryGetProperty("count", out var audioCount) || audioCount.GetInt32() == 0) throw new InvalidOperationException("No audio element matched the selector.");
                    if (!audio.TryGetProperty("liveAudioTracks", out var liveAudio) || liveAudio.GetInt32() == 0) throw new InvalidOperationException("Audio elements exist, but no live audio track is attached to their srcObject. This is not an acoustic loopback test.");
                    break;
                case "assert-inbound-video-rtp":
                    result.Diagnostics = await GetDiagnosticsAsync();
                    var videoStats = await GetInboundRtpStatsAsync("video");
                    result.Actual = videoStats.GetRawText();
                    if (!HasReceivedRtp(videoStats)) throw new InvalidOperationException("No inbound video RTP stats reported received packets/bytes. Check producer/consumer setup and peer connection instrumentation.");
                    break;
                case "assert-inbound-audio-rtp":
                    result.Diagnostics = await GetDiagnosticsAsync();
                    var audioStats = await GetInboundRtpStatsAsync("audio");
                    result.Actual = audioStats.GetRawText();
                    if (!HasReceivedRtp(audioStats)) throw new InvalidOperationException("No inbound audio RTP stats reported received packets/bytes. This measures received media packets, not physical audible sound.");
                    break;
                case "assert-outbound-audio-rtp":
                    result.Diagnostics = await GetDiagnosticsAsync();
                    var outboundAudioStats = await GetOutboundRtpStatsAsync("audio");
                    result.Actual = outboundAudioStats.GetRawText();
                    if (!HasReceivedRtp(outboundAudioStats)) throw new InvalidOperationException("No outbound audio RTP stats reported sent packets/bytes. Check microphone permission, mute state, and producer setup.");
                    break;
                case "assert-outbound-video-rtp":
                    result.Diagnostics = await GetDiagnosticsAsync();
                    var outboundVideoStats = await GetOutboundRtpStatsAsync("video");
                    result.Actual = outboundVideoStats.GetRawText();
                    if (!HasReceivedRtp(outboundVideoStats)) throw new InvalidOperationException("No outbound video RTP stats reported sent packets/bytes. Check camera/screen-share state and producer setup.");
                    break;
                case "wait-recording-status":
                    var recordingCheck = await WaitForRecordingStatusAsync(step);
                    result.Actual = recordingCheck.Actual;
                    if (!recordingCheck.Success) throw new InvalidOperationException(recordingCheck.Error);
                    break;
                case "wifi-cycle":
                    result.Actual = await CycleWifiAsync(step);
                    break;
                default:
                    throw new NotSupportedException($"Unknown browser step action '{step.Action}'. Supported: navigate, reload/refresh, click, fill, press, wait-for, assert-visible, assert-hidden, assert-text, assert-url-contains, wait-url-change, wait, screenshot, page-state, snapshot, wait-recording-status, assert-video-rendering, assert-audio-track-present, ensure-chat-open, assert-inbound-video-rtp, assert-inbound-audio-rtp, assert-outbound-audio-rtp, assert-outbound-video-rtp, ensure-mic-state, ensure-camera-state, ensure-screen-share-state, wifi-cycle.");
            }
            result.Success = true;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.Message;
            if (string.IsNullOrWhiteSpace(result.Actual)) result.Actual = "Step failed.";
            try
            {
                if (_page is not null)
                {
                    result.Diagnostics = await GetDiagnosticsAsync();
                    var screenshot = await CaptureScreenshotAsync("failed-step-" + stepNumber);
                    result.ScreenshotBase64 = Convert.ToBase64String(screenshot.Bytes);
                    result.ArtifactFileName = screenshot.FileName;
                }
            }
            catch (Exception evidenceError)
            {
                result.Diagnostics += "\nEvidence capture failed: " + evidenceError.Message;
            }
        }
        finally
        {
            // Every step gets browser diagnostics and a screenshot where the page remains available.
            // This gives the controller evidence for successful as well as failed actions.
            try
            {
                if (_page is not null && !_page.IsClosed)
                {
                    result.PageUrl = _page.Url;
                    result.PageTitle = await _page.TitleAsync();
                    if (string.IsNullOrWhiteSpace(result.Diagnostics))
                        result.Diagnostics = await GetDiagnosticsAsync();
                    if (string.IsNullOrWhiteSpace(result.ScreenshotBase64))
                    {
                        var evidence = await CaptureScreenshotAsync($"step-{stepNumber}-{step.Action}");
                        result.ScreenshotBase64 = Convert.ToBase64String(evidence.Bytes);
                        result.ArtifactFileName = evidence.FileName;
                    }
                }
            }
            catch (Exception evidenceError)
            {
                result.Diagnostics += "\nFinal evidence capture failed: " + evidenceError.Message;
            }
            result.CompletedAtUtc = DateTimeOffset.UtcNow;
        }
        return result;
    }

    private async Task EnsurePageAsync()
    {
        if (_page is not null && !_page.IsClosed) return;
        await _browserLock.WaitAsync();
        try
        {
            if (_page is not null && !_page.IsClosed) return;
            _playwright ??= await Playwright.CreateAsync();
            var args = new List<string>();
            if (_options.AutoSelectScreenShareSource) args.Add("--auto-select-desktop-capture-source=Entire screen");
            if (_options.UseFakeMediaDevices) args.Add("--use-fake-device-for-media-stream");
            // This bypasses Chromium's device permission popup; it does not replace camera/microphone hardware unless fake devices are enabled above.
            if (_options.GrantCameraMicrophonePermission) args.Add("--use-fake-ui-for-media-stream");
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = _options.Headless,
                Channel = string.IsNullOrWhiteSpace(_options.Channel) ? null : _options.Channel,
                Args = args
            });
            _context = await _browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 1440, Height = 900 },
                IgnoreHTTPSErrors = false,
                Permissions = _options.GrantCameraMicrophonePermission ? new[] { "camera", "microphone" } : Array.Empty<string>(),
                StorageStatePath = string.IsNullOrWhiteSpace(_options.StorageStatePath) ? null : Path.GetFullPath(_options.StorageStatePath)
            });
            await _context.AddInitScriptAsync("""
(() => {
  if (window.__trechtoTestPcCaptureInstalled) return;
  window.__trechtoTestPcCaptureInstalled = true;
  window.__trechtoTestPeerConnections = [];
  const NativePeerConnection = window.RTCPeerConnection;
  if (!NativePeerConnection) { window.__trechtoTestNativePcMissing = true; return; }
  try {
    const WrappedPeerConnection = new Proxy(NativePeerConnection, {
      construct(target, args, newTarget) {
        const pc = Reflect.construct(target, args, newTarget);
        try { window.__trechtoTestPeerConnections.push(pc); } catch (_) {}
        return pc;
      }
    });
    window.RTCPeerConnection = WrappedPeerConnection;
  } catch (error) { window.__trechtoTestPcPatchError = String(error); }
})();
""");
            _page = await _context.NewPageAsync();
            _page.Console += (_, message) => AddToQueue(_consoleLog, $"[{message.Type}] {message.Text}");
            _page.PageError += (_, error) => AddToQueue(_pageErrors, error);
            _page.RequestFailed += (_, request) => AddToQueue(_failedRequests, $"{request.Method} {request.Url}: {request.Failure}");
        }
        finally { _browserLock.Release(); }
    }


    private async Task<JsonElement> GetInboundRtpStatsAsync(string kind)
    {
        return await _page!.EvaluateAsync<JsonElement>("async kind => { const pcs=window.__trechtoTestPeerConnections||[]; const result=[]; for(let i=0;i<pcs.length;i++){const pc=pcs[i];try{const report=await pc.getStats();for(const s of report.values()){if(s.type==='inbound-rtp' && (s.kind||s.mediaType)===kind)result.push({peerIndex:i,connectionState:pc.connectionState,iceConnectionState:pc.iceConnectionState,kind:s.kind||s.mediaType,bytesReceived:s.bytesReceived||0,packetsReceived:s.packetsReceived||0,packetsLost:s.packetsLost||0,framesDecoded:s.framesDecoded||0,framesPerSecond:s.framesPerSecond||0,jitter:s.jitter||0,trackIdentifier:s.trackIdentifier||''});}}catch(error){result.push({peerIndex:i,error:String(error)});}}return {kind,peerConnectionCount:pcs.length,inbound:result,totalBytes:result.reduce((n,s)=>n+(s.bytesReceived||0),0),totalPackets:result.reduce((n,s)=>n+(s.packetsReceived||0),0)}; }", kind);
    }

    private static bool HasReceivedRtp(JsonElement stats)
    {
        return stats.TryGetProperty("inbound", out var inbound) && inbound.ValueKind == JsonValueKind.Array && inbound.EnumerateArray().Any(item =>
            (item.TryGetProperty("bytesReceived", out var bytes) && bytes.ValueKind == JsonValueKind.Number && bytes.GetDouble() > 0) ||
            (item.TryGetProperty("packetsReceived", out var packets) && packets.ValueKind == JsonValueKind.Number && packets.GetDouble() > 0));
    }

    private async Task<string> EnsureToggleStateAsync(string buttonSelector, string requestedState, string markerSelector, bool markerMeansOn, int timeoutMs)
    {
        var wantOn = requestedState.Equals("on", StringComparison.OrdinalIgnoreCase) || requestedState.Equals("true", StringComparison.OrdinalIgnoreCase);
        if (!wantOn && !requestedState.Equals("off", StringComparison.OrdinalIgnoreCase) && !requestedState.Equals("false", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("State must be 'on' or 'off'.");

        async Task<bool> ReadStateAsync()
        {
            return await _page!.EvaluateAsync<bool>("args => { const b=document.querySelector(args.buttonSelector); if (!b) return false; const pressed=b.getAttribute('aria-pressed'); if (pressed === 'true') return true; if (pressed === 'false') return false; const markerExists=!!b.querySelector(args.markerSelector); return args.markerMeansOn ? markerExists : !markerExists; }", new { buttonSelector, markerSelector, markerMeansOn });
        }

        var wasOn = await ReadStateAsync();
        if (wasOn == wantOn) return $"State already {(wantOn ? "ON" : "OFF")} based on the supplied component's SVG marker.";
        await _page!.Locator(buttonSelector).First.ClickAsync(new LocatorClickOptions { Timeout = timeoutMs });
        var deadline = DateTimeOffset.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(300);
            var nowOn = await ReadStateAsync();
            if (nowOn == wantOn) return $"Changed state from {(wasOn ? "ON" : "OFF")} to {(wantOn ? "ON" : "OFF")} and confirmed the SVG marker changed.";
        }
        throw new TimeoutException($"Clicked '{buttonSelector}' but the requested state {(wantOn ? "ON" : "OFF")} was not reflected by selector '{markerSelector}'. Check the component SVG markup and browser media permission errors.");
    }

    private async Task<string> GetDiagnosticsAsync()
    {
        var dom = "{}";
        try
        {
            var json = await _page!.EvaluateAsync<JsonElement>("async () => { const media=[...document.querySelectorAll('video,audio')].map(e=>({tag:e.tagName,id:e.id,paused:e.paused,readyState:e.readyState,currentTime:e.currentTime,videoWidth:e.videoWidth||0,videoHeight:e.videoHeight||0,networkState:e.networkState,tracks:e.srcObject&&e.srcObject.getTracks?e.srcObject.getTracks().map(t=>({kind:t.kind,enabled:t.enabled,readyState:t.readyState,muted:t.muted})):[] })); const pcs=window.__trechtoTestPeerConnections||[]; const peers=[]; for(let i=0;i<pcs.length;i++){const pc=pcs[i];const inbound=[],outbound=[];try{const stats=await pc.getStats();for(const s of stats.values()){if(s.type==='inbound-rtp')inbound.push({kind:s.kind||s.mediaType,bytesReceived:s.bytesReceived||0,packetsReceived:s.packetsReceived||0,packetsLost:s.packetsLost||0,framesDecoded:s.framesDecoded||0,framesPerSecond:s.framesPerSecond||0,jitter:s.jitter||0,audioLevel:s.audioLevel||0,trackIdentifier:s.trackIdentifier||'',timestamp:s.timestamp});else if(s.type==='outbound-rtp')outbound.push({kind:s.kind||s.mediaType,bytesSent:s.bytesSent||0,packetsSent:s.packetsSent||0,framesEncoded:s.framesEncoded||0,framesPerSecond:s.framesPerSecond||0,trackIdentifier:s.trackIdentifier||'',timestamp:s.timestamp});}}catch(error){inbound.push({error:String(error)});}peers.push({connectionState:pc.connectionState,iceConnectionState:pc.iceConnectionState,signalingState:pc.signalingState,inbound,outbound});} return {url:location.href,title:document.title,bodyText:(document.body?.innerText||'').slice(0,7000),media,peerCaptureInstalled:!!window.__trechtoTestPcCaptureInstalled,nativePeerConnectionMissing:!!window.__trechtoTestNativePcMissing,peerPatchError:window.__trechtoTestPcPatchError||'',peerConnections:peers}; }");
            dom = json.GetRawText();
        }
        catch (Exception ex) { dom = "DOM diagnostics failed: " + ex.Message; }
        string[] console; string[] errors; string[] requests;
        lock (_logLock) { console = _consoleLog.ToArray(); errors = _pageErrors.ToArray(); requests = _failedRequests.ToArray(); }
        return JsonSerializer.Serialize(new { page = dom, console, pageErrors = errors, failedRequests = requests }, new JsonSerializerOptions { WriteIndented = true });
    }

    private async Task<(byte[] Bytes, string FileName)> CaptureScreenshotAsync(string reason)
    {
        if (_page is null || _page.IsClosed) throw new InvalidOperationException("No open page to screenshot.");
        var safe = new string((reason ?? "evidence").Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(35).ToArray());
        if (string.IsNullOrWhiteSpace(safe)) safe = "evidence";
        var file = $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{_deviceId}-{safe}.png";
        var folder = Path.GetFullPath(_options.ArtifactsDirectory);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, file);
        var bytes = await _page.ScreenshotAsync(new PageScreenshotOptions { Path = path, FullPage = true, Animations = ScreenshotAnimations.Disabled });
        return (bytes, file);
    }

    private async Task<string> CycleWifiAsync(BrowserStep step)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("wifi-cycle is supported only on Windows and macOS test agents.");
        if (!_options.AllowWifiInterruption) throw new InvalidOperationException("Wi-Fi interruption is disabled. Set Browser:AllowWifiInterruption=true (or TRECHTO_TEST_ALLOW_WIFI_CYCLE=true) on this agent first.");
        var adapter = string.IsNullOrWhiteSpace(step.WifiAdapterName) ? _options.WifiAdapterName : step.WifiAdapterName;
        if (string.IsNullOrWhiteSpace(adapter)) throw new InvalidOperationException("Set Browser:WifiAdapterName or WifiAdapterName on the wifi-cycle step.");
        var duration = Math.Clamp(step.WaitSeconds <= 0 ? 15 : step.WaitSeconds, 5, 180);
        var internetProbeUrl = _options.InternetProbeUrl?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(internetProbeUrl) && !await IsEndpointReachableAsync(internetProbeUrl))
            throw new InvalidOperationException($"The configured internet probe '{internetProbeUrl}' is not reachable before Wi-Fi interruption. The harness will not start a test that cannot verify a real internet outage. Configure a reachable endpoint or set Browser:InternetProbeUrl to an empty string to disable this check.");

        var cycleStartedAt = DateTimeOffset.UtcNow;
        DateTimeOffset disabledAt;
        if (OperatingSystem.IsWindows())
        {
            var restoreMarker = Path.Combine(Path.GetTempPath(), $"trechto-wifi-restore-{Guid.NewGuid():N}.txt");
            var escapedMarker = restoreMarker.Replace("'", "''", StringComparison.Ordinal);
            var escapedAdapter = adapter.Replace("'", "''", StringComparison.Ordinal);
            var watchdogUtcTicks = cycleStartedAt.AddSeconds(duration + 10).UtcDateTime.Ticks;
            var restoreScript =
                "$ErrorActionPreference='Stop'; " +
                $"$marker='{escapedMarker}'; $watchdogTicks={watchdogUtcTicks}; " +
                "while (-not (Test-Path -LiteralPath $marker) -and [DateTimeOffset]::UtcNow.UtcDateTime.Ticks -lt $watchdogTicks) { Start-Sleep -Milliseconds 100 }; " +
                $"if (Test-Path -LiteralPath $marker) {{ try {{ $disabledAt=[DateTimeOffset]::Parse((Get-Content -LiteralPath $marker -Raw)); $target=$disabledAt.AddSeconds({duration}); while ([DateTimeOffset]::UtcNow -lt $target) {{ Start-Sleep -Milliseconds 100 }} }} catch {{ }} }}; " +
                $"Enable-NetAdapter -Name '{escapedAdapter}' -Confirm:$false -ErrorAction Stop; " +
                "Remove-Item -LiteralPath $marker -Force -ErrorAction SilentlyContinue";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(restoreScript));
            var restoreStart = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            _ = Process.Start(restoreStart) ?? throw new InvalidOperationException("Unable to start the independent Wi-Fi restoration process.");

            var disableScript = $"Disable-NetAdapter -Name '{escapedAdapter}' -Confirm:$false -ErrorAction Stop";
            var output = await RunProcessAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", disableScript]);
            if (output.ExitCode != 0) throw new InvalidOperationException($"Could not disable adapter '{adapter}' (exit {output.ExitCode}). Run the agent elevated and verify the adapter name. {output.StandardError} {output.StandardOutput}".Trim());
            disabledAt = DateTimeOffset.UtcNow;
            await File.WriteAllTextAsync(restoreMarker, disabledAt.ToString("O"));
        }
        else
        {
            var hardwarePort = await ResolveMacWifiPortAsync(adapter);
            await ScheduleMacWifiRestoreAsync(hardwarePort, duration);
            var disable = await RunProcessAsync("/usr/bin/sudo", ["-n", "/usr/sbin/networksetup", "-setairportpower", hardwarePort, "off"]);
            if (disable.ExitCode != 0) throw new InvalidOperationException($"Could not disable macOS Wi-Fi '{hardwarePort}'. Configure passwordless sudo access for networksetup and verify the service name. {disable.StandardError} {disable.StandardOutput}".Trim());
            disabledAt = DateTimeOffset.UtcNow;
        }

        // Confirm the fault injection actually removed internet access. If another adapter/VPN keeps the
        // machine online, mark the test failed rather than claiming that a reconnect test occurred.
        if (!string.IsNullOrWhiteSpace(internetProbeUrl) && !await ConfirmInternetDisconnectedAsync(internetProbeUrl, TimeSpan.FromSeconds(4)))
            throw new InvalidOperationException($"Wi-Fi adapter '{adapter}' was disabled, but internet probe '{internetProbeUrl}' remained reachable. Another active adapter (for example Ethernet), VPN, or alternate route may still be providing internet. The independent restoration process remains scheduled; disable alternate routes or use a dedicated Wi-Fi-only test device.");

        // Keep the browser command running locally through the entire outage; do not click Reconnect early.
        var remainingOutage = disabledAt.AddSeconds(duration) - DateTimeOffset.UtcNow;
        if (remainingOutage > TimeSpan.Zero) await Task.Delay(remainingOutage);
        var adapterBackUp = await WaitForWifiAdapterUpAsync(adapter, TimeSpan.FromSeconds(25));
        if (!adapterBackUp) throw new TimeoutException($"Wi-Fi adapter '{adapter}' was not reported Up after the scheduled {duration}-second outage. The independent restoration process may have failed; enable the adapter locally and inspect the controller report.");
        var networkReachable = await WaitForNetworkReachableAsync(TimeSpan.FromSeconds(35));
        if (!networkReachable) throw new TimeoutException($"The Wi-Fi adapter '{adapter}' reported Up, but the configured connectivity checks (controller health and internet probe) did not succeed within 35 seconds. The browser will not click Reconnect or refresh until connectivity returns; check Wi-Fi association, gateway/DNS, the internet probe URL, and routing.");
        await Task.Delay(TimeSpan.FromSeconds(5));
        var recoveredAt = DateTimeOffset.UtcNow;
        var totalElapsed = (recoveredAt - cycleStartedAt).TotalSeconds;
        var fromDisableToRecovered = (recoveredAt - disabledAt).TotalSeconds;
        return $"{(OperatingSystem.IsWindows() ? "Windows adapter" : "macOS Wi-Fi service")} '{adapter}' was successfully disabled at {disabledAt:O}. The internet probe {(string.IsNullOrWhiteSpace(internetProbeUrl) ? "was not configured; only adapter/controller recovery was checked" : $"'{internetProbeUrl}' was confirmed unreachable during the outage and reachable again after restoration")}. The adapter reported Up and configured connectivity probes passed, followed by a five-second stabilization wait, by {recoveredAt:O}. Elapsed time from successful disable until recovery and stabilization: {fromDisableToRecovered:0.0} seconds (requested outage: {duration} seconds; total action elapsed: {totalElapsed:0.0} seconds). The next step can now test automatic recovery or click the app's Reconnect control.";
    }

    private static async Task<(int ExitCode, string StandardOutput, string StandardError)> RunProcessAsync(string fileName, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start '{fileName}'.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await outputTask, await errorTask);
    }

    private static async Task<string> ResolveMacWifiPortAsync(string configuredPort)
    {
        var ports = await RunProcessAsync("/usr/sbin/networksetup", ["-listallhardwareports"]);
        if (ports.ExitCode != 0) throw new InvalidOperationException($"Could not enumerate macOS network hardware ports: {ports.StandardError}");
        var lines = ports.StandardOutput.Split('\n', StringSplitOptions.TrimEntries);
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("Hardware Port:", StringComparison.OrdinalIgnoreCase) &&
                (lines[i].Contains(configuredPort, StringComparison.OrdinalIgnoreCase) ||
                 (configuredPort.Equals("Wi-Fi", StringComparison.OrdinalIgnoreCase) && lines[i].Contains("AirPort", StringComparison.OrdinalIgnoreCase))) &&
                i + 2 < lines.Length && lines[i + 2].StartsWith("Device:", StringComparison.OrdinalIgnoreCase))
                return lines[i]["Hardware Port:".Length..].Trim();
        }
        throw new InvalidOperationException($"Could not find macOS Wi-Fi hardware port '{configuredPort}'. Check Browser:WifiAdapterName. Ports: {ports.StandardOutput}");
    }

    private static async Task ScheduleMacWifiRestoreAsync(string hardwarePort, int durationSeconds)
    {
        if (hardwarePort.Any(c => !char.IsLetterOrDigit(c) && c is not ' ' and not '-' and not '_' and not '.'))
            throw new InvalidOperationException($"Unexpected macOS hardware-port name '{hardwarePort}'. Refusing to schedule a shell command.");
        var script = $"(sleep {durationSeconds}; /usr/sbin/networksetup -setairportpower '{hardwarePort}' on) >/dev/null 2>&1 </dev/null &";
        var scheduled = await RunProcessAsync("/usr/bin/sudo", ["-n", "/bin/sh", "-c", script]);
        if (scheduled.ExitCode != 0)
            throw new InvalidOperationException($"Could not schedule independent Wi-Fi restoration for macOS service '{hardwarePort}'. Configure passwordless sudo for /usr/sbin/networksetup before enabling Wi-Fi fault injection. {scheduled.StandardError}");
    }

    private async Task<bool> WaitForNetworkReachableAsync(TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(_controllerUrl)) return false;
        var healthUrl = _controllerUrl + "/api/health";
        var internetProbeUrl = _options.InternetProbeUrl?.Trim() ?? string.Empty;
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            var controllerOk = await IsEndpointReachableAsync(healthUrl);
            var internetOk = string.IsNullOrWhiteSpace(internetProbeUrl) || await IsEndpointReachableAsync(internetProbeUrl);
            if (controllerOk && internetOk) return true;
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
        return false;
    }

    private static async Task<bool> IsEndpointReachableAsync(string url)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await ConnectivityProbeClient.SendAsync(request);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    private static async Task<bool> ConfirmInternetDisconnectedAsync(string url, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        var consecutiveFailures = 0;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await IsEndpointReachableAsync(url)) return false;
            consecutiveFailures++;
            if (consecutiveFailures >= 2) return true;
            await Task.Delay(TimeSpan.FromMilliseconds(400));
        }
        return consecutiveFailures >= 2;
    }

    private static async Task<bool> WaitForWifiAdapterUpAsync(string adapter, TimeSpan timeout)
    {
        if (OperatingSystem.IsMacOS())
        {
            var hardwarePort = await ResolveMacWifiPortAsync(adapter);
            var macDeadline = DateTimeOffset.UtcNow + timeout;
            while (DateTimeOffset.UtcNow < macDeadline)
            {
                var status = await RunProcessAsync("/usr/sbin/networksetup", ["-getairportpower", hardwarePort]);
                if (status.ExitCode == 0 && status.StandardOutput.Contains("On", StringComparison.OrdinalIgnoreCase)) return true;
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
            return false;
        }
        var escapedAdapter = adapter.Replace("'", "''", StringComparison.Ordinal);
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            var statusScript = $"$ErrorActionPreference='Stop'; (Get-NetAdapter -Name '{escapedAdapter}' -ErrorAction Stop).Status";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(statusScript));
            try
            {
                using var probe = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                if (probe is not null)
                {
                    var stdoutTask = probe.StandardOutput.ReadToEndAsync();
                    var stderrTask = probe.StandardError.ReadToEndAsync();
                    await probe.WaitForExitAsync();
                    var status = (await stdoutTask).Trim();
                    _ = await stderrTask;
                    if (probe.ExitCode == 0 && status.Equals("Up", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { /* The adapter may be transitioning; probe again until timeout. */ }
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
        return false;
    }

    private static string Required(string value, string name) => string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Step needs '{name}'.") : value;
    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";
    private void AddToQueue(Queue<string> queue, string value)
    {
        lock (_logLock)
        {
            queue.Enqueue($"{DateTimeOffset.UtcNow:O} {value}");
            while (queue.Count > 40) queue.Dequeue();
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (_context is not null) await _context.CloseAsync(); } catch { }
        try { if (_browser is not null) await _browser.CloseAsync(); } catch { }
        _playwright?.Dispose();
        _browserLock.Dispose();
        _commandLock.Dispose();
    }
}
