
using Microsoft.JSInterop;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.IService;
using System.Text.Json;
using TrechtoStreamSDK.Client.Services.EventArguments;
using TrechtoStreamSDK.Client.Services.Models;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Services
{
          public class MeetingRecordingSessionService : IAsyncDisposable
          {
                    // ═══════════════════════════════════════════════════════════════════════
                    //  Events
                    // ═══════════════════════════════════════════════════════════════════════
                    public bool IsSavingRecording { get; set; } = false;
                    public event EventHandler? OnRecordUploadComplete;
                    public event EventHandler<RecordingInfoEventArgs>? OnRecordingInfo;
                    public event EventHandler<RecordingErrorEventArgs>? OnRecordingError;
                    public event EventHandler? OnRecordSessionDisConnected;
                    public event EventHandler? OnRecordSessionConnected;
                    public event EventHandler? OnMediaRecordingStop;
                    public event EventHandler? OnDataUpload;
                    public event EventHandler? OnRecordingSaveStateChanged;
                    public event EventHandler? OnRecording;

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Constructor
                    // ═══════════════════════════════════════════════════════════════════════

                    public MeetingRecordingSessionService(   ILocalStorageService storageService,MeetingRoomService roomService, MeetingViewModel viewModel)
                    {
                              localStorage = storageService;
                              ViewModel = viewModel;
                              MeetService = roomService;
                              UserId = viewModel.MeetingParticipant.UserId;
                              SetupMeetSessionHandlers();
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Fields & Properties
                    // ═══════════════════════════════════════════════════════════════════════

                    private IJSObjectReference BlazorJS { get; set; } = null!;
                    private IJSRuntime? JS { get; set; }
                    private DotNetObjectReference<MeetingRecordingSessionService>? RecordingServiceJS { get; set; }

                    private bool _jsSocketOpen = false;
                    private bool _jsRecorderRunning = false;
                    public bool SHOULD_RECORD { get; set; } = false;
                    //
                    private int CHUNK_SIZE = 0;
                    public bool IsCurrentlyRecording =>   SHOULD_RECORD && _jsRecorderRunning;

              
                    public MeetingViewModel ViewModel { get; set; }
                    public MeetingRoomService MeetService { get; set; }
                   
                    public string WebSocketUrl { get; set; } = string.Empty;
             
                    public DateTimeOffset RecordStartTime { get; set; } = DateTimeOffset.MinValue;

                    public bool RequestingMemberStream { get; set; } = false;
                    public string RequestedMemebrStreamId { get; set; } = string.Empty;
                    private string ParticipantId { get; set; } = string.Empty;
                    private string MemberPresenting { get; set; } = string.Empty;
                    private string UserId { get; set; } = string.Empty;
                    public long BYTES_SENT { get; set; } = 0;
                    public long _jsPendingBytes { get; set; } = 0;
                    //Total bytes recorded by MediaRecorder
                    public long BYTES_RECORDED { get; set; } = 0;
                    public long RecordingTimeinSeconds { get 
                              {
                                        if (RecordStartTime == DateTimeOffset.MinValue)
                                        {
                                                  return 0;
                                        }
                                        else 
                                        {
                                                  return Convert.ToInt64((RecordStartTime - DateTimeOffset.UtcNow).TotalSeconds);
                                        }
                              } }
                    private RecordingSession recordSession { get; set; } = new RecordingSession();
                    private ILocalStorageService? localStorage;

                    private readonly Dictionary<string, Tuple<IJSObjectReference?, IJSObjectReference?>> ParticipantStreams = new();
                    // Serialize startup and all changes to the single video source being recorded.
                    // This prevents overlapping async start/stop-share callbacks from restoring an older presenter.
                    private readonly SemaphoreSlim _recordingStartGate = new(1, 1);
                    private readonly SemaphoreSlim _presenterSwitchGate = new(1, 1);
                    private readonly SemaphoreSlim _audioTrackGate = new(1, 1);
                    private IJSObjectReference? _recorderMicTrack;
                    private bool _mixerInitialized;
                    private bool _waitingForMeetingReconnect;
                    // Local screen capture can arrive before the meeting's presenter notification.
                    // A nullable override records that local capture lifecycle without relying on
                    // SignalR echoing the host's own presenter event back to the host.
                    private bool? _localScreenShareActiveOverride;
                    private TaskCompletionSource<bool>? _recordingSessionReady;
                    private bool _resumeExistingSessionOnly;
                    private readonly List<string> _screenPresenterStartOrder = new();
                    // A participant can contribute more than one audio producer (for example,
                    // microphone plus shared-tab audio). Track every one so all audio is mixed
                    // and all sources can be removed when that participant leaves.
                    private readonly Dictionary<string, HashSet<IJSObjectReference>> ParticipantAudioTracks = new();

                    private readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Meeting-session event wiring
                    // ═══════════════════════════════════════════════════════════════════════

                    public void SetupMeetSessionHandlers()
                    {
                              MeetService.OnMemberTrackReady += MeetServiceOnMemberTrackReady;
                              MeetService.OnLocalScreenAudioTrackReady += MeetServiceOnLocalScreenAudioTrackReady;
                              MeetService.OnMemberLeft += MeetServiceOnMemberLeft;
                              MeetService.OnMemberJoined += MeetServiceOnMemberJoined;
                              MeetService.OnDisconnected += MeetingServiceOnDisconnected;
                              MeetService.OnReconnected += MeetServiceOnReconnected;
                              MeetService.OnMediaSessionRestored += MeetServiceOnMediaSessionRestored;
                              MeetService.OnReconnecting += MeetingServiceOnReconnecting;
                              MeetService.OnRecordingSessionToken += MeetServiceOnRecordingSessionToken;
                              MeetService.OnMemberPresenting += MeetServiceOnMemberPresenting;
                              MeetService.OnStreamWipe += MeetServiceOnStreamWipe;
                              MeetService.OnSendTransportDisconnected += MeetServiceOnSendTransportDisconnected;
                    }

                    private async void MeetServiceOnSendTransportDisconnected(object? sender, EventArgs e)
                    {
                              await SetSurrogateMediaStream();
                    }

                    private async void MeetServiceOnStreamWipe(object? sender, EventArgs e)
                    {
                              if (!SHOULD_RECORD) return;
                              _waitingForMeetingReconnect = true;
                              await SetSurrogateMediaStream();
                    }

                    private async void MeetServiceOnLocalScreenAudioTrackReady(object? sender, ParticipantTrackReadyArgs e)
                    {
                              if (!SHOULD_RECORD || !_mixerInitialized || BlazorJS is null) return;
                              await SetMemberAudioTrack(ViewModel.MeetingParticipant.Id, e.Track);
                    }

                    private IJSObjectReference? FindRemoteScreenVideoTrack(string participantId)
                    {
                              // Prefer the track that the SFU identified as the screen producer. This avoids
                              // accidentally recording a presenter's still-active camera instead of their screen.
                              return ViewModel.MemberTracks.LastOrDefault(x =>
                                        x.ParticipantId == participantId &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase) &&
                                        x.IsScreen)?.TrackJSObject;
                    }

                    private bool IsLocalScreenShareActive()
                    {
                              if (MeetService.ScreenVideoTrack is null) return false;

                              // LoadScreenVideoTrack fires before SwapTracks marks the participant as
                              // Screen=true and before the server can echo MemberScreenPresent. The
                              // local capture callback is authoritative for that short startup window.
                              return _localScreenShareActiveOverride ??
                                        (MeetService.IsScreenSharing || ViewModel.MeetingParticipant.Screen);
                    }

                    private bool IsScreenPresenterActive(string participantId)
                    {
                              if (string.IsNullOrWhiteSpace(participantId)) return false;
                              if (participantId == ViewModel.MeetingParticipant.Id)
                                        return IsLocalScreenShareActive();
                              return ViewModel.JoinedParticipants.Any(x => x.Id == participantId && x.Screen);
                    }

                    private string? GetActiveScreenPresenterId(string? excludingParticipantId = null)
                    {
                              var orderedPresenter = _screenPresenterStartOrder.LastOrDefault(id =>
                                        id != excludingParticipantId && IsScreenPresenterActive(id));
                              if (!string.IsNullOrWhiteSpace(orderedPresenter)) return orderedPresenter;

                              var localId = ViewModel.MeetingParticipant.Id;
                              if (localId != excludingParticipantId && IsLocalScreenShareActive()) return localId;

                              return ViewModel.JoinedParticipants.LastOrDefault(x =>
                                        x.Screen && x.Id != excludingParticipantId)?.Id;
                    }

                    private IJSObjectReference? FindPresenterScreenVideoTrack(string participantId)
                    {
                              if (participantId == ViewModel.MeetingParticipant.Id)
                                        return IsLocalScreenShareActive() ? MeetService.ScreenVideoTrack : null;
                              return FindRemoteScreenVideoTrack(participantId);
                    }

                    private bool IsExplicitScreenVideoTrack(string participantId, IJSObjectReference videoTrack)
                    {
                              if (participantId == ViewModel.MeetingParticipant.Id &&
                                        ReferenceEquals(videoTrack, MeetService.ScreenVideoTrack))
                                        return true;

                              return ViewModel.MemberTracks.Any(x =>
                                        x.ParticipantId == participantId &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase) &&
                                        x.IsScreen && ReferenceEquals(x.TrackJSObject, videoTrack));
                    }

                    private IJSObjectReference? GetCurrentLocalCameraTrack()
                    {
                              return ViewModel.MeetingParticipant.Camera ? MeetService.CameraVideoTrack : null;
                    }

                    private IJSObjectReference? FindLatestVideoTrack(string participantId)
                    {
                              return ViewModel.MemberTracks.LastOrDefault(x =>
                                        x.ParticipantId == participantId &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase))?.TrackJSObject;
                    }

                    private async void MeetServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {
                              var recorderParticipantId = ViewModel.MeetingParticipant.Id;
                              if (e.ParticipantId == recorderParticipantId)
                                        _localScreenShareActiveOverride = e.ToggleAction;
                              _screenPresenterStartOrder.RemoveAll(id => id == e.ParticipantId);
                              if (e.ToggleAction) _screenPresenterStartOrder.Add(e.ParticipantId);

                              if (!SHOULD_RECORD || BlazorJS is null || !_mixerInitialized) return;
                              try
                              {
                                        await _presenterSwitchGate.WaitAsync();
                                        try
                                        {
                                                  if (!SHOULD_RECORD) return;
                                                  // The newest active screen share wins, including the recorder's own
                                                  // share. Without an active share we fall back to the recorder camera;
                                                  // if it is off, the canvas deliberately remains black.
                                                  await ApplyPreferredVideoSourceCore();
                                        }
                                        finally
                                        {
                                                  _presenterSwitchGate.Release();
                                        }
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Failed to switch recording video after presenter event {e.ParticipantId}: {ex.Message}");
                              }
                    }

                    private async void MeetServiceOnRecordingSessionToken(object? sender, RecordSessionTokenEventArgs e)
                    {
                              if (!SHOULD_RECORD || BlazorJS is null) return;
                              var completion = _recordingSessionReady;
                              try
                              {
                                        // InitiateSession awaits the recording SignalR connection and the
                                        // server's InitiateRecordingSession call. The recorder must not emit
                                        // chunks before this finishes, otherwise `connection` can still be null.
                                        var resumedOrStarted = await BlazorJS.InvokeAsync<bool>("InitiateSession", e.Token, _resumeExistingSessionOnly);
                                        completion?.TrySetResult(resumedOrStarted);
                              }
                              catch (Exception ex)
                              {
                                        completion?.TrySetException(ex);
                                        AppLog.Log($"[REC] Failed to initialize upload session: {ex.Message}");
                              }
                    }
                    
                    public void DismissMeetSessionHandlers()
                    {
                              MeetService.OnMemberTrackReady -= MeetServiceOnMemberTrackReady;
                              MeetService.OnLocalScreenAudioTrackReady -= MeetServiceOnLocalScreenAudioTrackReady;
                              MeetService.OnMemberLeft -= MeetServiceOnMemberLeft;
                              MeetService.OnMemberJoined -= MeetServiceOnMemberJoined;
                              MeetService.OnDisconnected -= MeetingServiceOnDisconnected;
                              MeetService.OnReconnected -= MeetServiceOnReconnected;
                              MeetService.OnMediaSessionRestored -= MeetServiceOnMediaSessionRestored;
                              MeetService.OnReconnecting -= MeetingServiceOnReconnecting;
                    }
                    
                    private async void MeetServiceOnReconnected(object? sender, EventArgs e)
                    {
                              AppLog.Log("[REC] Meeting reconnected.");
                              if (SHOULD_RECORD)
                              {
                                        await SetConnected();
                              }
                    }

                    private async void MeetingServiceOnReconnecting(object? sender, EventArgs e)
                    {
                              //AppLog.Log($"[REC] Meeting reconnecting. IS_STREAM_STARTED={IS_STREAM_STARTED}");
                              if (SHOULD_RECORD)
                              {
                                        await SetDisconnected();
                              }
                    }

                    private async void MeetingServiceOnDisconnected(object? sender, EventArgs e)
                    {

                              if (BlazorJS is null || !IsCurrentlyRecording) return;
                              AppLog.Log("[REC ] OnDisconnected event triggered in RecordingService .");
                              await SetDisconnected();
                    }

                    private void MeetServiceOnMemberJoined(object? sender, ParticipantJoinedArgs e)
                    {
                    }

                    private async void MeetServiceOnMemberLeft(object? sender, ParticipantLeftArgs e)
                    {
                              _screenPresenterStartOrder.RemoveAll(id => id == e.ParticipantId);
                              if (BlazorJS is null || !IsCurrentlyRecording) return;
                              await RemovePeerStream(e.ParticipantId);
                    }

                    private async void MeetServiceOnMemberTrackReady(object? sender, ParticipantTrackReadyArgs e)
                    {
                              var recorderId = ViewModel.MeetingParticipant.Id;

                              // The local display-capture callback is the earliest reliable indicator
                              // that the host has chosen to share their screen. Do not wait for a
                              // SignalR presenter echo: in a host-only meeting there may be no echo.
                              if (e.ParticipantId == recorderId && e.IsScreen &&
                                        string.Equals(e.Kind, "video", StringComparison.OrdinalIgnoreCase))
                              {
                                        _localScreenShareActiveOverride = true;
                                        _screenPresenterStartOrder.RemoveAll(id => id == recorderId);
                                        _screenPresenterStartOrder.Add(recorderId);

                                        if (BlazorJS is not null && SHOULD_RECORD && _mixerInitialized)
                                        {
                                                  try
                                                  {
                                                            await _presenterSwitchGate.WaitAsync();
                                                            try
                                                            {
                                                                      if (SHOULD_RECORD)
                                                                      {
                                                                                MemberPresenting = recorderId;
                                                                                await SetMemberVideoTrackCore(recorderId, e.Track);
                                                                                AppLog.Log("[REC] Selected the host's local screen-share track for recording.");
                                                                      }
                                                            }
                                                            finally { _presenterSwitchGate.Release(); }
                                                  }
                                                  catch (Exception ex)
                                                  {
                                                            AppLog.Log($"[REC] Failed to select the host's local screen-share track: {ex.Message}");
                                                  }
                                        }
                                        return;
                              }

                              if (BlazorJS is null || !SHOULD_RECORD)
                              {
                                        AppLog.Log("[REC] Track ready but not recording — ignoring.");
                                        return;
                              }

                              if (string.Equals(e.Kind, "audio", StringComparison.OrdinalIgnoreCase))
                              {
                                        AppLog.Log($"[REC] Audio track ready: {e.ParticipantId}");
                                        if (e.ParticipantId == recorderId && !e.IsScreen)
                                        {
                                                  // Reacquired local microphones replace only the primary mic;
                                                  // screen/tab audio and all remote audio remain additive.
                                                  await ReplaceUserAudioTrack(e.Track);
                                        }
                                        else
                                        {
                                                  await SetMemberAudioTrack(e.ParticipantId, e.Track);
                                        }
                                        return;
                              }

                              if (!string.Equals(e.Kind, "video", StringComparison.OrdinalIgnoreCase)) return;

                              // If the active presenter publishes both camera and screen tracks, never allow a
                              // late camera consumer to replace their explicitly tagged screen track.
                              var activePresenterId = GetActiveScreenPresenterId();
                              var activeRemoteShare = e.ParticipantId != recorderId &&
                                        e.ParticipantId == activePresenterId &&
                                        ViewModel.JoinedParticipants.Any(x => x.Id == e.ParticipantId && x.Screen);
                              var preferredTrack = activeRemoteShare
                                        ? FindRemoteScreenVideoTrack(e.ParticipantId) ?? e.Track
                                        : e.Track;
                              await SetMemberVideoTrack(e.ParticipantId, preferredTrack);
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Public helpers
                    // ═══════════════════════════════════════════════════════════════════════
                    public string RecordFileName { get; set; } = Guid.NewGuid().ToString();
                     string baseurl ="";
                    public string RecordingId { get; set; } = string.Empty;
                    public void SetBaseUrl(string url) => baseurl = url;
                    public void SetRecordingId(string id) => RecordingId = id;

                
                    public double ToKBs(long b) => Math.Round(b / 1024.0, 2);
                    public double ToMBs(long b) => Math.Round(b / (1024.0 * 1024.0), 2);

                    public async Task SetSurrogateMediaStream()
                    {
                              if (!SHOULD_RECORD || BlazorJS is null) return;
                              await BlazorJS.InvokeVoidAsync("SetWaitingForHost", true);
                    }

                    public Task StartRecordingSession()
                    {
                              return StartRecordingSession(ViewModel.MeetingParticipant.Id, MeetService.MicAudioTrack, MeetService.CameraVideoTrack, false);
                    }

                    public async Task<bool> StartRecordingSession(string recorderParticipantId, IJSObjectReference? recorderAudioTrack, IJSObjectReference? recorderVideoTrack, bool resumeOnly = false)
                    {
                              await _recordingStartGate.WaitAsync();
                              try
                              {
                                        if (SHOULD_RECORD || _jsRecorderRunning) return true;
                                        if (BlazorJS is null) throw new InvalidOperationException("Recording JavaScript module has not been initialized.");

                                        // Initialize the JS mixer BEFORE enabling track callbacks or awaiting the token.
                                        // Otherwise an audio callback can mark a track as handled while audioCtx is null,
                                        // and that track will then be skipped by the initial track-seeding pass.
                                        await BlazorJS.InvokeVoidAsync("InitMixer", new { width = 1280, height = 720, frameRate = 30 });
                                        _mixerInitialized = true;

                                        // Track capture can finish or be toggled while InitMixer awaits JS.
                                        // Re-read the service's current tracks so startup does not seed an ended
                                        // track reference captured before the mixer initialized.
                                        // Keep the local mic track in the mix even when currently muted.
                                        // A disabled MediaStreamTrack is silent, but will produce audio again
                                        // when the host unmutes without requiring a replacement track event.
                                        recorderAudioTrack = MeetService.MicAudioTrack ?? recorderAudioTrack;
                                        recorderVideoTrack = ViewModel.MeetingParticipant.Camera
                                                  ? MeetService.CameraVideoTrack ?? recorderVideoTrack
                                                  : null;
                                        _recorderMicTrack = recorderAudioTrack;

                                        await _presenterSwitchGate.WaitAsync();
                                        try
                                        {
                                                  MemberPresenting = GetActiveScreenPresenterId() ?? recorderParticipantId;
                                                  SHOULD_RECORD = true;

                                                  // Seed every currently unmuted/available audio producer before the
                                                  // recorder starts. The JS mixer de-duplicates tracks and handles
                                                  // audio continuously, away from the UI render loop.
                                                  if (recorderAudioTrack is not null)
                                                            await SetMemberAudioTrack(recorderParticipantId, recorderAudioTrack);
                                                  if (MeetService.ScreenAudioTrack is not null)
                                                            await SetMemberAudioTrack(recorderParticipantId, MeetService.ScreenAudioTrack);

                                                  foreach (var track in ViewModel.MemberTracks.ToList())
                                                  {
                                                            if (track.TrackJSObject is null) continue;
                                                            if (string.Equals(track.Kind, "audio", StringComparison.OrdinalIgnoreCase))
                                                                      await SetMemberAudioTrack(track.ParticipantId, track.TrackJSObject);
                                                            else if (string.Equals(track.Kind, "video", StringComparison.OrdinalIgnoreCase) && track.ParticipantId != MemberPresenting)
                                                                      await SetMemberVideoTrackCore(track.ParticipantId, track.TrackJSObject);
                                                  }

                                                  // Video is one selected source: any active screen share wins (including
                                                  // the local host's share); otherwise use local camera or a black canvas.
                                                  await ApplyPreferredVideoSourceCore();
                                        }
                                        finally
                                        {
                                                  _presenterSwitchGate.Release();
                                        }

                                        // The server returns the token via an event; that event also initializes
                                        // the upload SignalR connection. Explicitly wait for that async event handler
                                        // before starting MediaRecorder to eliminate the `connection is null` race.
                                        _resumeExistingSessionOnly = resumeOnly;
                                        _recordingSessionReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                                        await MeetService.InvokeGetRecordingSessionToken();
                                        var sessionReady = await _recordingSessionReady.Task.WaitAsync(TimeSpan.FromSeconds(30));
                                        if (!sessionReady)
                                        {
                                                  AppLog.Log("[REC] Resume-only check found no recoverable recording session; leaving recording stopped.");
                                                  SHOULD_RECORD = false;
                                                  ViewModel.IsRecording = false;
                                                  _mixerInitialized = false;
                                                  try { await BlazorJS.InvokeVoidAsync("DisposeMixer"); } catch { }
                                                  ParticipantAudioTracks.Clear();
                                                  ParticipantStreams.Clear();
                                                  _recorderMicTrack = null;
                                                  _screenPresenterStartOrder.Clear();
                                                  return false;
                                        }
                                        await BlazorJS.InvokeVoidAsync("StartRecordingSession");
                                        ViewModel.IsRecording = true;
                                        return true;
                              }
                              catch
                              {
                                        SHOULD_RECORD = false;
                                        ViewModel.IsRecording = false;
                                        _mixerInitialized = false;
                                        try { if (BlazorJS is not null) await BlazorJS.InvokeVoidAsync("DisposeMixer"); } catch { }
                                        ParticipantAudioTracks.Clear();
                                        ParticipantStreams.Clear();
                                        _recorderMicTrack = null;
                                        _screenPresenterStartOrder.Clear();
                                        throw;
                              }
                              finally
                              {
                                        _recordingSessionReady = null;
                                        _resumeExistingSessionOnly = false;
                                        _recordingStartGate.Release();
                              }
                    }
                    public async Task StopRecordingSession() 
                    {
                              await Task.Run( async () =>
                              {
                                        IsSavingRecording = true;
                                        OnRecordingSaveStateChanged?.Invoke(this, EventArgs.Empty);
                                        await BlazorJS.InvokeVoidAsync("CompleteRecordingSession");
                              });
                             
                              SHOULD_RECORD = false;


                    }

                    public Task SetOnReconnect(bool flag) => Task.CompletedTask;

                    // ═══════════════════════════════════════════════════════════════════════
                    //  JS module init & recording parameters
                    // ═══════════════════════════════════════════════════════════════════════

                    public async Task InitJSModule()
                    {
                              BlazorJS = await JS!.InvokeAsync<IJSObjectReference>("import", "./js/RecordingSession.js");
                            
                    }

                    public async Task SetRecordingParameters( IJSRuntime js,string participantId,DotNetObjectReference<MeetingRecordingSessionService> service, int interval = 1000)
                    {
                              SetupRecordingParameters(ViewModel.Meeting.Id, participantId);
                              JS = js;
                              RecordFileName=ViewModel.Meeting.Title;
                              RecordingServiceJS = service;
                              await InitJSModule();
                              await BlazorJS.InvokeAsync<IJSObjectReference>("SetupParameters", new { recordingid = RecordingId, meetingid = ViewModel.Meeting.Id, userid = UserId, participantid = ParticipantId, endpoint = baseurl, recordingsession = RecordingServiceJS });
                             
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Connect / disconnect
                    // ═══════════════════════════════════════════════════════════════════════
                    public async Task ReConnectionSession() 
                    {
                              // Explicit meeting reconnect should resume the current recording; a fresh
                              // page load uses InitiateSession and creates/finalizes sessions separately.
                              await BlazorJS.InvokeVoidAsync("InitiateConnectionSession", true);
                    }
                    public async Task SetDisconnected()
                    {
                              if (!SHOULD_RECORD || BlazorJS is null) return;
                              AppLog.Log("[REC] SetDisconnected; keeping MediaRecorder running on the waiting slate.");
                              _waitingForMeetingReconnect = true;
                              // Paint the waiting slate before track cleanup. The media recorder continues recording;
                              // only the composed video changes, and audio-track management remains asynchronous.
                              await BlazorJS.InvokeVoidAsync("SetWaitingForHost", true);
                              await ClearStreamExceptUser();
                              await BlazorJS.InvokeVoidAsync("PauseRecordingSession");
                              await BlazorJS.InvokeVoidAsync("SetWaitingForHost", true);
                    }

                    public async Task SetConnected()
                    {
                              if (!SHOULD_RECORD || BlazorJS is null) return;
                              AppLog.Log("[REC] Meeting SignalR reconnected; preserving the existing recording and reconnecting its uploader.");
                              // Do not clear the waiting slate here: MeetingRoomService raises
                              // OnMediaSessionRestored only after its reconnect/transport workflow completes.
                              await ReConnectionSession();
                    }

                    private async void MeetServiceOnMediaSessionRestored(object? sender, EventArgs e)
                    {
                              if (!SHOULD_RECORD || BlazorJS is null || !_mixerInitialized || !_waitingForMeetingReconnect) return;
                              try
                              {
                                        await _presenterSwitchGate.WaitAsync();
                                        try
                                        {
                                                  if (!SHOULD_RECORD) return;

                                                  // A prior false presenter notification can be stale across transport
                                                  // recreation. Re-derive local share state before restoring its audio/video.
                                                  _localScreenShareActiveOverride = null;

                                                  // Re-seed current audio sources after reconnect. Tracks that become
                                                  // available later are handled by OnMemberTrackReady as usual.
                                                  var localId = ViewModel.MeetingParticipant.Id;
                                                  if (MeetService.MicAudioTrack is not null)
                                                            await ReplaceUserAudioTrack(MeetService.MicAudioTrack);
                                                  if (IsLocalScreenShareActive() && MeetService.ScreenAudioTrack is not null)
                                                            await SetMemberAudioTrack(localId, MeetService.ScreenAudioTrack);
                                                  foreach (var track in ViewModel.MemberTracks.ToList())
                                                  {
                                                            if (track.TrackJSObject is not null &&
                                                                      string.Equals(track.Kind, "audio", StringComparison.OrdinalIgnoreCase))
                                                                      await SetMemberAudioTrack(track.ParticipantId, track.TrackJSObject);
                                                  }

                                                  // Permit newly restored consumer callbacks to attach video even if they
                                                  // arrive while this handler still owns the presenter-switch gate.
                                                  _waitingForMeetingReconnect = false;
                                                  await ApplyPreferredVideoSourceCore(allowWhileWaitingForReconnect: true);
                                                  // The reconnect workflow has completed. Remove the waiting text even
                                                  // when neither camera nor screen is available; that state is black.
                                                  await BlazorJS.InvokeVoidAsync("SetWaitingForHost", false);
                                                  AppLog.Log("[REC] Recording video/audio sources restored after meeting reconnect.");
                                        }
                                        finally
                                        {
                                                  _presenterSwitchGate.Release();
                                        }
                              }
                              catch (Exception ex)
                              {
                                        _waitingForMeetingReconnect = true;
                                        try { await BlazorJS.InvokeVoidAsync("SetWaitingForHost", true); } catch { }
                                        AppLog.Log($"[REC] Failed to restore recording sources after meeting reconnect: {ex.Message}");
                              }
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Upload session startup
                    // ═══════════════════════════════════════════════════════════════════════

                    public void  SetupRecordingParameters(string meetingid, string participantId)
                    {
                              // The recording service is a singleton and can be constructed before
                              // the waiting-room/join response populates MeetingParticipant. Refresh
                              // the stable account identity now, rather than using a stale empty ID.
                              UserId = ViewModel.MeetingParticipant.UserId;
                              if (string.IsNullOrWhiteSpace(UserId))
                                        UserId = participantId;

                              recordSession.MeetingId = meetingid;
                              recordSession.RecordingId = RecordingId;
                              recordSession.IsStarted = true;
                              ParticipantId = participantId;
                              RecordStartTime = DateTimeOffset.UtcNow;
                              WebSocketUrl = (baseurl.Contains("https")
                                  ? baseurl.Replace("https", "wss")
                                  : baseurl.Replace("http", "ws"))
                                  + $"ws?userId={UserId}&meetingId={ViewModel.Meeting.Id}";
                              
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Session control messages
                    // ═══════════════════════════════════════════════════════════════════════

                  


                    // ═══════════════════════════════════════════════════════════════════════
                    //  Credentials fetch
                    // ═══════════════════════════════════════════════════════════════════════

                    public async Task<MeetingRecordingCreateResponse> GetRecordingCredentialKeys(MeetingRecordingUrlRequest request)
                    {
                              AppLog.Log("[REC] Fetching recording credentials...");
                              var httpClient = new HttpClient();
                              var url = baseurl + "api/meetings/meeting-cloud-record";
                              var httpContent = new StringContent(JsonSerializer.Serialize(request), null, "application/json");
                              var response = await httpClient.PostAsync(url, httpContent);

                              AppLog.Log($"[REC] Credentials success: {response.IsSuccessStatusCode}");
                              if (response.IsSuccessStatusCode)
                              {
                                        var content = await response.Content.ReadAsStringAsync();
                                        var dataResponse = JsonSerializer.Deserialize<StreamSDKResponse>(content, jsonOptions);
                                        if (dataResponse?.Status == true)
                                        {
                                                  var raw = JsonSerializer.Serialize(dataResponse.Data);
                                                  var recording = JsonSerializer.Deserialize<MeetingRecordingCreateResponse>(raw, jsonOptions);
                                                  AppLog.Log(JsonSerializer.Serialize(recording));
                                                  return recording;
                                        }
                              }
                              return null;
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  [JSInvokable] callbacks — JS calls these, never passes byte[]
                    // ═══════════════════════════════════════════════════════════════════════

                    [JSInvokable]
                    public async Task OnJSRecordingReady()
                    {
                              if (BlazorJS is null || !_mixerInitialized) return;
                              await _presenterSwitchGate.WaitAsync();
                              try
                              {
                                        if (!SHOULD_RECORD) return;
                                        var localId = ViewModel.MeetingParticipant.Id;
                                        if (MeetService.MicAudioTrack is not null)
                                                  await ReplaceUserAudioTrack(MeetService.MicAudioTrack);
                                        if (IsLocalScreenShareActive() && MeetService.ScreenAudioTrack is not null)
                                                  await SetMemberAudioTrack(localId, MeetService.ScreenAudioTrack);
                                        foreach (var track in ViewModel.MemberTracks.ToList())
                                        {
                                                  if (track.TrackJSObject is not null &&
                                                            string.Equals(track.Kind, "audio", StringComparison.OrdinalIgnoreCase))
                                                            await SetMemberAudioTrack(track.ParticipantId, track.TrackJSObject);
                                        }
                                        await ApplyPreferredVideoSourceCore();
                              }
                              finally
                              {
                                        _presenterSwitchGate.Release();
                              }
                    }

                    [JSInvokable]
                    public Task OnJsRecordingStarted()
                    {
                              AppLog.Log("[REC] JS: MediaRecorder started.");
                              RecordStartTime = DateTimeOffset.UtcNow;
                              _jsRecorderRunning = true;
                              OnRecording?.Invoke(this, EventArgs.Empty);
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public void OnJsRecordingStopped()
                    {
                              AppLog.Log("[REC] JS: MediaRecorder stopped.");
                              _jsRecorderRunning = false;
                              OnMediaRecordingStop?.Invoke(this, EventArgs.Empty);
                    }

                    [JSInvokable]
                    public void OnJsRecordingError(string error)
                    {
                              AppLog.Log($"[REC] JS: MediaRecorder error: {error}");
                              OnRecordingError?.Invoke(this, new RecordingErrorEventArgs { ErrorMessage = error });
                    }

                    [JSInvokable]
                    public Task OnJsBytesRecorded(long bytes)
                    {
                              BYTES_RECORDED += bytes;
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task OnJsSocketOpened()
                    {
                              AppLog.Log("[REC] JS: Upload socket opened.");
                              _jsSocketOpen = true;
                              return Task.CompletedTask;
                    }


                    [JSInvokable]
                    public Task OnJsSocketClosed(bool wasClean)
                    {
                              AppLog.Log($"[REC] JS: Socket closed. wasClean={wasClean}");
                              _jsSocketOpen = false;
                             OnRecordSessionDisConnected?.Invoke(this, EventArgs.Empty);
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task OnJsSocketReconnecting(int attempt)
                    {
                              AppLog.Log($"[REC] JS: Socket reconnect attempt #{attempt}.");
                              _jsSocketOpen = false;
                              OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs
                              {
                                        Message = "Waiting for recorder to reconnect"
                              });
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task OnJsSocketReconnected()
                    {
                              AppLog.Log("[REC] JS: Socket reconnected.");
                              _jsSocketOpen = true;
                              OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs
                              {
                                        Message = "Recorder reconnected"
                              });
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task OnJsBytesUploaded(long bytes)
                    {
                              BYTES_SENT += bytes;
                              

                              OnDataUpload?.Invoke(this, EventArgs.Empty);
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task OnJsPendingBytes(long pending)
                    {
                              _jsPendingBytes = pending;
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public async Task OnJsUploadComplete()
                    {
                              AppLog.Log("[REC] JS: Upload complete.");
                              foreach (var peer in ViewModel.MemberTracks.ToList())
                                        await RemovePeerStream(peer.ParticipantId);
                              await BlazorJS.InvokeVoidAsync("DisposeMixer");
                              _mixerInitialized = false;
                              MemberPresenting = string.Empty;
                              _screenPresenterStartOrder.Clear();
                              ParticipantAudioTracks.Clear();
                              ParticipantStreams.Clear();
                              _recorderMicTrack = null;
                              _jsPendingBytes = 0;
                              ViewModel.IsRecording = false;

                              OnRecordUploadComplete?.Invoke(this, EventArgs.Empty);
                              IsSavingRecording = false;
                              OnRecordingSaveStateChanged?.Invoke(this, EventArgs.Empty);
                              //localStorage?.Clear();
                              if (MeetService.IsLeavingMeeting)
                              {
                                        await MeetService.LeaveMeeting();
                              }
                            //  return Task.CompletedTask;
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Stream / track management  (IJSObjectReference handles only, no bytes)
                    // ═══════════════════════════════════════════════════════════════════════

                    public async Task AddUserStreams(string userid, IJSObjectReference? audioTrack, IJSObjectReference? videoTrack)
                    {
                              // This argument is the meeting participant ID, not the account/user ID
                              // used in recording-session payloads.
                              await AddPeerStream(userid, audioTrack, videoTrack);
                    }

                    public async Task UpdateUserVideoTrack(IJSObjectReference newTrack)
                    {
                             
                              if (MemberPresenting == ViewModel.MeetingParticipant.Id)
                              {
                                        await ReplaceUserVideoTrack(newTrack);
                              }
                    }

                    public async Task UpdateUserAudioTrack(IJSObjectReference newTrack)
                    {
                              await ReplaceUserAudioTrack(newTrack);
                          
                    }

                    public async Task<IJSObjectReference> CreateStream(IJSObjectReference? audioTrack, IJSObjectReference? videoTrack)
                    {
                              return await BlazorJS.InvokeAsync<IJSObjectReference>("createMediaStream", audioTrack, videoTrack);
                    }

                    public async Task SetMemberAudioTrack(string participant, IJSObjectReference audioTrack)
                    {
                              if (audioTrack is null || BlazorJS is null) return;

                              await _audioTrackGate.WaitAsync();
                              try
                              {
                                        ParticipantStreams.TryGetValue(participant, out var existing);
                                        var primaryAudioTrack = existing?.Item1;
                                        var videoTrack = existing?.Item2;

                                        if (!ParticipantAudioTracks.TryGetValue(participant, out var audioTracks))
                                        {
                                                  audioTracks = new HashSet<IJSObjectReference>();
                                                  ParticipantAudioTracks[participant] = audioTracks;
                                        }

                                        // Serialize interop and bookkeeping. A track only becomes "handled" in
                                        // C# after the browser confirms that it was inserted into the mix.
                                        if (!audioTracks.Contains(audioTrack))
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddAudioTrack", audioTrack);
                                                  audioTracks.Add(audioTrack);
                                        }

                                        primaryAudioTrack ??= audioTrack;
                                        ParticipantStreams[participant] = new(primaryAudioTrack, videoTrack);
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Could not add audio track for {participant}; it remains retryable: {ex.Message}");
                              }
                              finally
                              {
                                        _audioTrackGate.Release();
                              }
                    }

                    public async Task SetMemberVideoTrack(string participant, IJSObjectReference videoTrack)
                    {
                              await _presenterSwitchGate.WaitAsync();
                              try { await SetMemberVideoTrackCore(participant, videoTrack); }
                              finally { _presenterSwitchGate.Release(); }
                    }

                    private async Task SetMemberVideoTrackCore(string participant, IJSObjectReference videoTrack, bool allowWhileWaitingForReconnect = false)
                    {
                              if (videoTrack is null || BlazorJS is null) return;
                              IJSObjectReference? audioTrack = null;
                              ParticipantStreams.TryGetValue(participant, out var existing);
                              if (existing is not null) audioTrack = existing.Item1;

                              var activePresenterId = GetActiveScreenPresenterId();
                              var explicitScreenTrack = IsExplicitScreenVideoTrack(participant, videoTrack);
                              var isLocalDefaultVideo = participant == ViewModel.MeetingParticipant.Id && !explicitScreenTrack;
                              var shouldDisplay = MemberPresenting == participant &&
                                        (activePresenterId is null
                                                  ? isLocalDefaultVideo
                                                  : activePresenterId == participant && explicitScreenTrack);

                              if (shouldDisplay && (!_waitingForMeetingReconnect || allowWhileWaitingForReconnect))
                              {
                                        try
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddVideoTrack", videoTrack);
                                                  MemberPresenting = participant;
                                                  RequestingMemberStream = false;
                                                  RequestedMemebrStreamId = string.Empty;
                                        }
                                        catch (Exception ex)
                                        {
                                                  AppLog.Log($"[REC] Failed to attach video track for presenter {participant}: {ex.Message}");
                                        }
                              }

                              // A late camera callback must not overwrite the selected screen track in our
                              // participant cache. Retain the current cached video while that participant's
                              // active screen share is the selected source.
                              var cachedVideo = existing?.Item2;
                              if (activePresenterId == participant && explicitScreenTrack)
                                        cachedVideo = videoTrack;
                              else if (existing is null || cachedVideo is null || activePresenterId is null)
                                        cachedVideo = videoTrack;
                              ParticipantStreams[participant] = new(audioTrack, cachedVideo);
                    }

                    public async Task ReplaceUserAudioTrack(IJSObjectReference newTrack)
                    {
                              if (newTrack is null || BlazorJS is null) return;
                              var participant = ViewModel.MeetingParticipant.Id;

                              await _audioTrackGate.WaitAsync();
                              try
                              {
                                        ParticipantStreams.TryGetValue(participant, out var entry);

                                        if (!ParticipantAudioTracks.TryGetValue(participant, out var currentAudioTracks))
                                        {
                                                  currentAudioTracks = new HashSet<IJSObjectReference>();
                                                  ParticipantAudioTracks[participant] = currentAudioTracks;
                                        }

                                        // AddAudioTrack is idempotent and also resumes a suspended AudioContext.
                                        // Run it even for the same track, because unmuting usually re-enables the
                                        // existing MediaStreamTrack instead of creating a replacement.
                                        await BlazorJS.InvokeVoidAsync("AddAudioTrack", newTrack);
                                        currentAudioTracks.Add(newTrack);
                                        if (ReferenceEquals(_recorderMicTrack, newTrack))
                                        {
                                                  ParticipantStreams[participant] = new(newTrack, entry?.Item2);
                                                  return;
                                        }

                                        // Add the replacement first to avoid a gap in the recording. Only remove
                                        // the previous primary microphone; local screen/tab audio remains mixed.
                                        var oldMicTrack = _recorderMicTrack;
                                        _recorderMicTrack = newTrack;
                                        if (oldMicTrack is not null && !ReferenceEquals(oldMicTrack, newTrack))
                                        {
                                                  try { await BlazorJS.InvokeVoidAsync("RemoveAudioTrack", oldMicTrack); }
                                                  catch (Exception ex) { AppLog.Log($"[REC] Could not remove replaced microphone track: {ex.Message}"); }
                                                  currentAudioTracks.Remove(oldMicTrack);
                                        }

                                        ParticipantStreams[participant] = new(newTrack, entry?.Item2);
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Failed to replace recorder microphone track; the last successfully mixed mic remains active: {ex.Message}");
                              }
                              finally
                              {
                                        _audioTrackGate.Release();
                              }
                    }

                    public async Task ReplaceUserVideoTrack(IJSObjectReference newTrack)
                    {
                              if (newTrack is null) return;
                              var participant = ViewModel.MeetingParticipant.Id;
                              ParticipantStreams.TryGetValue(participant, out var entry);
                              ParticipantStreams[participant] = new(entry?.Item1, newTrack);
                              if (MemberPresenting == participant)
                              {
                                        await ApplyPreferredVideoSourceCore();
                              }
                    }

                    public async Task AddPeerStream(string peerid, IJSObjectReference? audioTrack, IJSObjectReference? videoTrack)
                    {
                              AppLog.Log($"[REC] AddPeerStream {peerid}");
                              ParticipantStreams[peerid] = new(audioTrack, videoTrack);
                              if (audioTrack is not null)
                              {
                                        if (!ParticipantAudioTracks.TryGetValue(peerid, out var tracks))
                                        {
                                                  tracks = new HashSet<IJSObjectReference>();
                                                  ParticipantAudioTracks[peerid] = tracks;
                                        }
                                        if (tracks.Add(audioTrack))
                                        {
                                                  try { await BlazorJS.InvokeVoidAsync("AddAudioTrack", audioTrack); } catch { }
                                        }
                              }
                              // Adding the recorder's own tracks must not override a different
                              // participant who is currently screen sharing.
                              if (videoTrack is not null && MemberPresenting == peerid)
                              {
                                        try { await SetMemberVideoTrackCore(peerid, videoTrack); } catch { }
                              }
                    }

                    public async Task RemovePeerStream(string peerid)
                    {
                              if (!ParticipantStreams.TryGetValue(peerid, out var entry) &&
                                        !ParticipantAudioTracks.ContainsKey(peerid)) return;

                              ParticipantStreams.Remove(peerid);
                              await _audioTrackGate.WaitAsync();
                              try
                              {
                                        if (ParticipantAudioTracks.Remove(peerid, out var audioTracks))
                                        {
                                                  foreach (var audioTrack in audioTracks)
                                                  {
                                                            try { await BlazorJS.InvokeVoidAsync("RemoveAudioTrack", audioTrack); }
                                                            catch (Exception e) { AppLog.Log($"Error removing audio track for user {peerid}: {e.Message}"); }
                                                  }
                                        }
                                        else if (entry?.Item1 is not null)
                                        {
                                                  try { await BlazorJS.InvokeVoidAsync("RemoveAudioTrack", entry.Item1); }
                                                  catch (Exception e) { AppLog.Log($"Error removing audio track for user {peerid}: {e.Message}"); }
                                        }
                              }
                              finally
                              {
                                        _audioTrackGate.Release();
                              }

                              if (MemberPresenting == peerid && entry?.Item2 is not null)
                              {
                                        try { await BlazorJS.InvokeVoidAsync("RemoveVideoTrack"); }
                                        catch (Exception e) { AppLog.Log($"Error removing video track for user {peerid}: {e.Message}"); }
                              }

                              if (peerid == MemberPresenting)
                              {
                                        var recorderId = ViewModel.MeetingParticipant.Id;
                                        var nextPresenter = ViewModel.JoinedParticipants.LastOrDefault(x => x.Screen && x.Id != peerid && x.Id != recorderId);
                                        var nextTrack = nextPresenter is null ? null : FindRemoteScreenVideoTrack(nextPresenter.Id);
                                        if (nextPresenter is not null && nextTrack is not null)
                                        {
                                                  MemberPresenting = nextPresenter.Id;
                                                  await SetMemberVideoTrack(nextPresenter.Id, nextTrack);
                                        }
                                        else
                                        {
                                                  try { await PresentUserStream(); } catch { }
                                        }
                              }
                    }

                    private async Task ClearStreamExceptUser()
                    {
                              foreach (var id in ParticipantStreams.Keys.Where(k => k != ViewModel.MeetingParticipant.Id).ToList())
                                        await RemovePeerStream(id);
                    }

                  //  public async Task<IJSObjectReference> GetRecordingStream() =>await BlazorJS.InvokeAsync<IJSObjectReference>("mergerGetResult", _jsMergerRef);

                    public async Task PresentPeerStream(string peerid)
                    {
                              if (!SHOULD_RECORD || !_mixerInitialized || !_jsRecorderRunning) return;
                              await _presenterSwitchGate.WaitAsync();
                              try
                              {
                                        var desiredTrack = ViewModel.JoinedParticipants.Any(x => x.Id == peerid && x.Screen)
                                                  ? FindRemoteScreenVideoTrack(peerid)
                                                  : FindLatestVideoTrack(peerid);
                                        if (desiredTrack is not null)
                                        {
                                                  MemberPresenting = peerid;
                                                  await SetMemberVideoTrackCore(peerid, desiredTrack);
                                                  RequestingMemberStream = false;
                                                  RequestedMemebrStreamId = string.Empty;
                                        }
                                        else
                                        {
                                                  RequestingMemberStream = true;
                                                  RequestedMemebrStreamId = peerid;
                                                  AppLog.Log($"[REC] Requested presenter video {peerid}; waiting for its consumer track.");
                                        }
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Failed to display recording presenter {peerid}: {ex.Message}");
                              }
                              finally
                              {
                                        _presenterSwitchGate.Release();
                              }
                    }

                    public async Task PresentPeerStream(string peerid, int width, int height)
                    {
                              await PresentPeerStream(peerid);
                    }

                    public async Task PresentUserStream()
                    {
                              await _presenterSwitchGate.WaitAsync();
                              try { await PresentUserStreamCore(); }
                              finally { _presenterSwitchGate.Release(); }
                    }

                    private async Task PresentUserStreamCore()
                    {
                              await ApplyPreferredVideoSourceCore();
                    }

                    private async Task ApplyPreferredVideoSourceCore(bool allowWhileWaitingForReconnect = false)
                    {
                              if (BlazorJS is null) return;
                              var activePresenterId = GetActiveScreenPresenterId();
                              if (!string.IsNullOrWhiteSpace(activePresenterId))
                              {
                                        MemberPresenting = activePresenterId;
                                        var screenTrack = FindPresenterScreenVideoTrack(activePresenterId);
                                        if (screenTrack is not null)
                                        {
                                                  RequestedMemebrStreamId = string.Empty;
                                                  RequestingMemberStream = false;
                                                  await SetMemberVideoTrackCore(activePresenterId, screenTrack, allowWhileWaitingForReconnect);
                                        }
                                        else
                                        {
                                                  // The state says a participant is sharing, but its screen consumer
                                                  // has not arrived yet. Do not substitute a camera feed for the
                                                  // screen share; use black until the actual screen track is ready.
                                                  RequestedMemebrStreamId = activePresenterId;
                                                  RequestingMemberStream = true;
                                                  await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                                        }
                                        return;
                              }

                              var participantId = ViewModel.MeetingParticipant.Id;
                              ParticipantStreams.TryGetValue(participantId, out var user);
                              var localCameraTrack = GetCurrentLocalCameraTrack();
                              MemberPresenting = participantId;
                              RequestedMemebrStreamId = string.Empty;
                              RequestingMemberStream = false;
                              if (localCameraTrack is not null)
                              {
                                        ParticipantStreams[participantId] = new(user?.Item1, localCameraTrack);
                                        if (!_waitingForMeetingReconnect || allowWhileWaitingForReconnect)
                                                  await BlazorJS.InvokeVoidAsync("AddVideoTrack", localCameraTrack);
                              }
                              else
                              {
                                        // No active screen share and no local camera: keep the recorded canvas black.
                                        ParticipantStreams[participantId] = new(user?.Item1, null);
                                        await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                              }

                              if (ParticipantAudioTracks.TryGetValue(participantId, out var audioTracks))
                              {
                                        foreach (var audioTrack in audioTracks)
                                                  await BlazorJS.InvokeVoidAsync("AddAudioTrack", audioTrack);
                              }
                              else if (user?.Item1 is not null)
                              {
                                        await BlazorJS.InvokeVoidAsync("AddAudioTrack", user.Item1);
                              }
                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Private helpers
                    // ═══════════════════════════════════════════════════════════════════════

                    private string BuildStartPayload(string message) => JsonSerializer.Serialize(new RecordSessionPacket
                        {
                                  Data = JsonSerializer.Serialize(new MeetingRecordingStartRequest
                                  {
                                            MeetingId = recordSession.MeetingId,
                                            ParticipantId = ParticipantId,
                                            RecordingId = recordSession.RecordingId,
                                            UserId = UserId
                                  }),
                                  Message = message
                        });

                    // ═══════════════════════════════════════════════════════════════════════
                    //  IAsyncDisposable
                    // ═══════════════════════════════════════════════════════════════════════

                    async ValueTask IAsyncDisposable.DisposeAsync()
                    {
                              DismissMeetSessionHandlers();

                              if (BlazorJS is not null)
                                        try { await BlazorJS.InvokeVoidAsync("destroyWorker"); } catch { }

                           
                              foreach (var stream in ParticipantStreams)
                              {
                                        if (stream.Value.Item1 is not null)
                                                  try { await stream.Value.Item1.DisposeAsync(); } catch { }
                                        if (stream.Value.Item2 is not null)
                                                  try { await stream.Value.Item2.DisposeAsync(); } catch { }
                              }
                              ParticipantStreams.Clear();
                              ParticipantAudioTracks.Clear();
                    }
          }
}
