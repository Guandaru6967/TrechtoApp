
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
                    private TaskCompletionSource<bool>? _recordingSessionReady;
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
                              if (!SHOULD_RECORD)
                              {
                                        return;
                              }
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

                    private IJSObjectReference? FindLatestVideoTrack(string participantId)
                    {
                              return ViewModel.MemberTracks.LastOrDefault(x =>
                                        x.ParticipantId == participantId &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase))?.TrackJSObject;
                    }

                    private async void MeetServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {
                              // Keep a start-order independent of the current meeting-list order.
                              var recorderParticipantId = ViewModel.MeetingParticipant.Id;
                              _screenPresenterStartOrder.RemoveAll(id => id == e.ParticipantId);
                              if (e.ToggleAction && e.ParticipantId != recorderParticipantId)
                                        _screenPresenterStartOrder.Add(e.ParticipantId);

                              // Per requirement, the recording participant's camera remains the default;
                              // only another participant's active screen share replaces it.
                              if (e.ParticipantId == recorderParticipantId) return;
                              if (!SHOULD_RECORD || BlazorJS is null || !_mixerInitialized) return;

                              try
                              {
                                        await _presenterSwitchGate.WaitAsync();
                                        try
                                        {
                                                  if (!SHOULD_RECORD) return;

                                                  if (e.ToggleAction)
                                                  {
                                                            MemberPresenting = e.ParticipantId;
                                                            IJSObjectReference? videoTrack = FindRemoteScreenVideoTrack(e.ParticipantId);

                                                            if (videoTrack is not null)
                                                            {
                                                                      await SetMemberVideoTrackCore(e.ParticipantId, videoTrack);
                                                            }
                                                            else
                                                            {
                                                                      // The share notification can arrive before its consumer track.
                                                                      // Keep the intended owner; OnMemberTrackReady will attach it when available.
                                                                      RequestedMemebrStreamId = e.ParticipantId;
                                                                      RequestingMemberStream = true;
                                                            }
                                                            return;
                                                  }

                                                  var recorderId = ViewModel.MeetingParticipant.Id;
                                                  var activePresenterIds = _screenPresenterStartOrder
                                                            .Where(id => id != e.ParticipantId && id != recorderId && ViewModel.JoinedParticipants.Any(x => x.Id == id && x.Screen))
                                                            .ToList();
                                                  var nextPresenterId = activePresenterIds.LastOrDefault()
                                                            ?? ViewModel.JoinedParticipants.LastOrDefault(x => x.Screen && x.Id != e.ParticipantId && x.Id != recorderId)?.Id;

                                                  if (!string.IsNullOrWhiteSpace(nextPresenterId))
                                                  {
                                                            MemberPresenting = nextPresenterId;
                                                            var nextTrack = FindRemoteScreenVideoTrack(nextPresenterId);
                                                            if (nextTrack is not null)
                                                            {
                                                                      await SetMemberVideoTrackCore(nextPresenterId, nextTrack);
                                                            }
                                                            else
                                                            {
                                                                      // Temporarily show the recorder's own camera while the next share consumer arrives.
                                                                      var localCameraTrack = MeetService.CameraVideoTrack;
                                                                      if (localCameraTrack is not null)
                                                                                await BlazorJS.InvokeVoidAsync("AddVideoTrack", localCameraTrack);
                                                                      RequestedMemebrStreamId = nextPresenterId;
                                                                      RequestingMemberStream = true;
                                                            }
                                                  }
                                                  else
                                                  {
                                                            await PresentUserStreamCore();
                                                  }
                                        }
                                        finally
                                        {
                                                  _presenterSwitchGate.Release();
                                        }
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Failed to switch the recording video source for presenter event {e.ParticipantId}: {ex.Message}");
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
                                        await BlazorJS.InvokeVoidAsync("InitiateSession", e.Token);
                                        completion?.TrySetResult(true);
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
                              if (BlazorJS is null || !IsCurrentlyRecording) return;
                              await RemovePeerStream(e.ParticipantId);
                    }

                    private async void MeetServiceOnMemberTrackReady(object? sender, ParticipantTrackReadyArgs e)
                    {
                              if (BlazorJS is null || !SHOULD_RECORD)
                              {
                                        AppLog.Log("[REC] Track ready but not recording — ignoring.");
                                        return;
                              }

                              if (e.Kind == "audio")
                              {
                                        AppLog.Log($"[REC] Audio track ready: {e.ParticipantId}");
                                        if (e.ParticipantId == ViewModel.MeetingParticipant.Id && !e.IsScreen)
                                        {
                                                  // The local microphone may be reacquired after a device toggle or
                                                  // reconnect. Replace only the primary mic; keep tab/share audio.
                                                  await ReplaceUserAudioTrack(e.Track);
                                        }
                                        else
                                        {
                                                  // Every remote audio producer and every screen-share audio producer
                                                  // is additive; none should replace another participant's audio.
                                                  await SetMemberAudioTrack(e.ParticipantId, e.Track);
                                        }
                              }
                              else if (e.Kind == "video")
                              {
                                        var recorderId = ViewModel.MeetingParticipant.Id;
                                        if (e.ParticipantId == recorderId && e.IsScreen)
                                        {
                                                  // Keep the recorder camera as the baseline even if the recorder
                                                  // starts their own screen share.
                                                  return;
                                        }

                                        // Store the incoming track. If this participant is currently sharing,
                                        // prefer their explicitly tagged screen producer; never let a camera
                                        // consumer that arrives later replace the screen in the recording.
                                        var activeRemoteShare = e.ParticipantId != recorderId &&
                                                  e.ParticipantId == MemberPresenting &&
                                                  ViewModel.JoinedParticipants.Any(x => x.Id == e.ParticipantId && x.Screen);
                                        var preferredTrack = activeRemoteShare
                                                  ? FindRemoteScreenVideoTrack(e.ParticipantId) ?? e.Track
                                                  : e.Track;
                                        await SetMemberVideoTrack(e.ParticipantId, preferredTrack);
                              }
                              var nopresenter = (e.ParticipantId == ViewModel.MeetingParticipant.Id && (MemberPresenting == string.Empty && RequestedMemebrStreamId == string.Empty));
                              if (e.Kind == "video" &&( e.ParticipantId == RequestedMemebrStreamId || nopresenter))
                              {
                                        AppLog.Log($"[REC] Presenting requested peer video: {e.ParticipantId}");
                                        await PresentPeerStream(e.ParticipantId);
                              }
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
                              await BlazorJS.InvokeVoidAsync("SetWaitingForHost", true);
                    }

                    public Task StartRecordingSession()
                    {
                              return StartRecordingSession(ViewModel.MeetingParticipant.Id, MeetService.MicAudioTrack, MeetService.CameraVideoTrack);
                    }

                    public async Task StartRecordingSession(string recorderParticipantId, IJSObjectReference? recorderAudioTrack, IJSObjectReference? recorderVideoTrack)
                    {
                              await _recordingStartGate.WaitAsync();
                              try
                              {
                                        if (SHOULD_RECORD || _jsRecorderRunning) return;
                                        if (BlazorJS is null) throw new InvalidOperationException("Recording JavaScript module has not been initialized.");

                                        // Initialize the JS mixer BEFORE enabling track callbacks or awaiting the token.
                                        // Otherwise an audio callback can mark a track as handled while audioCtx is null,
                                        // and that track will then be skipped by the initial track-seeding pass.
                                        await BlazorJS.InvokeVoidAsync("InitMixer");
                                        _mixerInitialized = true;

                                        // Track capture can finish or be toggled while InitMixer awaits JS.
                                        // Re-read the service's current tracks so startup does not seed an ended
                                        // track reference captured before the mixer initialized.
                                        recorderAudioTrack = ViewModel.MeetingParticipant.Mic
                                                  ? MeetService.MicAudioTrack ?? recorderAudioTrack
                                                  : null;
                                        recorderVideoTrack = ViewModel.MeetingParticipant.Camera
                                                  ? MeetService.CameraVideoTrack ?? recorderVideoTrack
                                                  : null;
                                        _recorderMicTrack = recorderAudioTrack;

                                        await _presenterSwitchGate.WaitAsync();
                                        try
                                        {
                                                  var activePresenterId = _screenPresenterStartOrder
                                                            .LastOrDefault(id => id != recorderParticipantId && ViewModel.JoinedParticipants.Any(x => x.Id == id && x.Screen))
                                                            ?? ViewModel.JoinedParticipants.LastOrDefault(x => x.Screen && x.Id != recorderParticipantId)?.Id;
                                                  MemberPresenting = activePresenterId ?? recorderParticipantId;
                                                  SHOULD_RECORD = true;

                                                  // Seed the recorder camera and every local/remote audio source before
                                                  // MediaRecorder starts. Local screen-share video is intentionally not
                                                  // selected as the recording video source.
                                                  if (recorderAudioTrack is not null)
                                                            await SetMemberAudioTrack(recorderParticipantId, recorderAudioTrack);
                                                  if (MeetService.ScreenAudioTrack is not null)
                                                            await SetMemberAudioTrack(recorderParticipantId, MeetService.ScreenAudioTrack);
                                                  if (recorderVideoTrack is not null)
                                                            await SetMemberVideoTrackCore(recorderParticipantId, recorderVideoTrack);

                                                  foreach (var track in ViewModel.MemberTracks.ToList())
                                                  {
                                                            if (track.TrackJSObject is null) continue;
                                                            if (string.Equals(track.Kind, "audio", StringComparison.OrdinalIgnoreCase))
                                                                      await SetMemberAudioTrack(track.ParticipantId, track.TrackJSObject);
                                                            else if (string.Equals(track.Kind, "video", StringComparison.OrdinalIgnoreCase) && track.ParticipantId != MemberPresenting)
                                                                      await SetMemberVideoTrackCore(track.ParticipantId, track.TrackJSObject);
                                                  }

                                                  if (activePresenterId is not null)
                                                  {
                                                            var activeScreenTrack = FindRemoteScreenVideoTrack(activePresenterId);
                                                            if (activeScreenTrack is not null)
                                                                      await SetMemberVideoTrackCore(activePresenterId, activeScreenTrack);
                                                            else
                                                            {
                                                                      // Keep the recording's baseline camera while the first screen consumer arrives.
                                                                      RequestedMemebrStreamId = activePresenterId;
                                                                      RequestingMemberStream = true;
                                                                      if (recorderVideoTrack is not null)
                                                                                await BlazorJS.InvokeVoidAsync("AddVideoTrack", recorderVideoTrack);
                                                            }
                                                  }
                                        }
                                        finally
                                        {
                                                  _presenterSwitchGate.Release();
                                        }

                                        // The server returns the token via an event; that event also initializes
                                        // the upload SignalR connection. Explicitly wait for that async event handler
                                        // before starting MediaRecorder to eliminate the `connection is null` race.
                                        _recordingSessionReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                                        await MeetService.InvokeGetRecordingSessionToken();
                                        await _recordingSessionReady.Task.WaitAsync(TimeSpan.FromSeconds(30));
                                        await BlazorJS.InvokeVoidAsync("StartRecordingSession");
                                        ViewModel.IsRecording = true;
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
                              await BlazorJS.InvokeVoidAsync("InitiateConnectionSession");
                    }
                    public async Task SetDisconnected()
                    {
                              if (SHOULD_RECORD==false)
                              {
                                        return;
                              }
                              AppLog.Log("[REC] SetDisconnected.");
                              await ClearStreamExceptUser();
                              await BlazorJS.InvokeVoidAsync("PauseRecordingSession");
                    }

                    public async Task SetConnected()
                    {
                              if (SHOULD_RECORD == false)
                              {
                                        return;
                              }
                              AppLog.Log("[REC] SetReConnected.");
                              
                             // await BlazorJS.InvokeVoidAsync("ResumeRecordingSession");
                              await ReConnectionSession();

                    }

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Upload session startup
                    // ═══════════════════════════════════════════════════════════════════════

                    public void  SetupRecordingParameters(string meetingid, string participantId)
                    {
                            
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
                                        var recorderId = ViewModel.MeetingParticipant.Id;
                                        var activePresenterId = _screenPresenterStartOrder
                                                  .LastOrDefault(id => id != recorderId && ViewModel.JoinedParticipants.Any(x => x.Id == id && x.Screen))
                                                  ?? ViewModel.JoinedParticipants.LastOrDefault(x => x.Screen && x.Id != recorderId)?.Id;
                                        if (activePresenterId is not null)
                                        {
                                                  MemberPresenting = activePresenterId;
                                                  var screenTrack = FindRemoteScreenVideoTrack(activePresenterId);
                                                  if (screenTrack is not null)
                                                            await SetMemberVideoTrackCore(activePresenterId, screenTrack);
                                                  else
                                                  {
                                                            RequestedMemebrStreamId = activePresenterId;
                                                            RequestingMemberStream = true;
                                                            if (MeetService.CameraVideoTrack is not null)
                                                                      await BlazorJS.InvokeVoidAsync("AddVideoTrack", MeetService.CameraVideoTrack);
                                                  }
                                        }
                                        else
                                        {
                                                  await PresentUserStreamCore();
                                        }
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

                    private async Task SetMemberVideoTrackCore(string participant, IJSObjectReference videoTrack)
                    {
                              if (videoTrack is null || BlazorJS is null) return;
                              IJSObjectReference? audioTrack = null;
                              if (ParticipantStreams.TryGetValue(participant, out var existing))
                                        audioTrack = existing.Item1;

                              var isLocalRecorder = participant == ViewModel.MeetingParticipant.Id;
                              var isActiveRemoteScreenPresenter = !isLocalRecorder &&
                                        ViewModel.JoinedParticipants.Any(x => x.Id == participant && x.Screen);
                              var isExplicitScreenTrack = ViewModel.MemberTracks.Any(x =>
                                        x.ParticipantId == participant &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase) &&
                                        x.IsScreen && ReferenceEquals(x.TrackJSObject, videoTrack));

                              if (MemberPresenting == participant && (!isActiveRemoteScreenPresenter || isExplicitScreenTrack))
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
                              ParticipantStreams[participant] = new(audioTrack, videoTrack);
                    }

                    public async Task ReplaceUserAudioTrack(IJSObjectReference newTrack)
                    {
                              if (newTrack is null || BlazorJS is null) return;
                              var participant = ViewModel.MeetingParticipant.Id;

                              await _audioTrackGate.WaitAsync();
                              try
                              {
                                        ParticipantStreams.TryGetValue(participant, out var entry);
                                        if (ReferenceEquals(_recorderMicTrack, newTrack)) return;

                                        if (!ParticipantAudioTracks.TryGetValue(participant, out var currentAudioTracks))
                                        {
                                                  currentAudioTracks = new HashSet<IJSObjectReference>();
                                                  ParticipantAudioTracks[participant] = currentAudioTracks;
                                        }

                                        // Add the replacement first to avoid a gap in the recording. Only remove
                                        // the previous primary microphone; local screen/tab audio remains mixed.
                                        await BlazorJS.InvokeVoidAsync("AddAudioTrack", newTrack);
                                        currentAudioTracks.Add(newTrack);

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
                                        await BlazorJS.InvokeVoidAsync("AddVideoTrack", newTrack);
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
                                        try { await BlazorJS.InvokeVoidAsync("AddVideoTrack", videoTrack); } catch { }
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
                                                  await SetMemberVideoTrackCore(peerid, desiredTrack);
                                                  MemberPresenting = peerid;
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
                              var participantId = ViewModel.MeetingParticipant.Id;
                              ParticipantStreams.TryGetValue(participantId, out var user);
                              var localCameraTrack = MeetService.CameraVideoTrack;
                              if (localCameraTrack is not null)
                              {
                                        ParticipantStreams[participantId] = new(user?.Item1, localCameraTrack);
                                        await BlazorJS.InvokeVoidAsync("AddVideoTrack", localCameraTrack);
                              }
                              else
                              {
                                        // Don't keep a stopped screen-share track displayed after
                                        // sharing ends when the local camera is unavailable/off.
                                        ParticipantStreams[participantId] = new(user?.Item1, null);
                                        await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                              }
                              MemberPresenting = participantId;

                              if (ParticipantAudioTracks.TryGetValue(participantId, out var audioTracks))
                              {
                                        foreach (var audioTrack in audioTracks)
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddAudioTrack", audioTrack);
                                        }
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
