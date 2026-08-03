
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

                    public event EventHandler? OnRecordUploadComplete;
                    public event EventHandler<RecordingInfoEventArgs>? OnRecordingInfo;
                    public event EventHandler<RecordingErrorEventArgs>? OnRecordingError;
                    public event EventHandler? OnRecordSessionDisConnected;
                    public event EventHandler? OnRecordSessionConnected;
                    public event EventHandler? OnMediaRecordingStop;
                    public event EventHandler? OnDataUpload;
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

                    private readonly Dictionary<string, Tuple<IJSObjectReference?, IJSObjectReference?>>
                        ParticipantStreams = new();

                    private readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

                    // ═══════════════════════════════════════════════════════════════════════
                    //  Meeting-session event wiring
                    // ═══════════════════════════════════════════════════════════════════════

                    public void SetupMeetSessionHandlers()
                    {
                              MeetService.OnMemberTrackReady += MeetServiceOnMemberTrackReady;
                              MeetService.OnMemberLeft += MeetServiceOnMemberLeft;
                              MeetService.OnMemberJoined += MeetServiceOnMemberJoined;
                              MeetService.OnDisconnected += MeetingServiceOnDisconnected;
                              MeetService.OnReconnected += MeetServiceOnReconnected;
                              MeetService.OnReconnecting += MeetingServiceOnReconnecting;
                              MeetService.OnRecordingSessionToken += MeetServiceOnRecordingSessionToken;
                              MeetService.OnMemberPresenting += MeetServiceOnMemberPresenting;
                    }

                    private async void MeetServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {
                              if (!SHOULD_RECORD) 
                              {
                                        return;
                              }
                              if (MemberPresenting == e.ParticipantId) 
                              {
                                        AppLog.Log("[REC] Memberpresenting has been set");
                                        return;
                              }
                              IJSObjectReference? audio_track = null;
                              IJSObjectReference? video_track = null;
                              MemberPresenting = e.ParticipantId;
                              var data=ParticipantStreams.FirstOrDefault(x => x.Key == MemberPresenting);
                              if (ParticipantStreams.TryGetValue(MemberPresenting, out var existing))
                              {
                                        audio_track = existing.Item1;
                                        video_track = existing.Item2;
                              }
                              var membertrackobject = ViewModel.MemberTracks.FirstOrDefault(x => x.ParticipantId == MemberPresenting && x.Kind=="video");
                              if (membertrackobject is not null)
                              {
                                         video_track = membertrackobject.TrackJSObject;
                              }
                              //Console.WriteLine($"[REC] Requested Member stream {MemberPresenting}  == participant {MemberPresenting}, is requesting : {RequestingMemberStream} video_track is not null: {video_track is not null} {data.Value.Item2} {data.Value.Item1}");
                              if (video_track is not null)
                              {
                                        //AppLog.Log("Removing Main Video track");
                                        // await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                                        AppLog.Log("Adding Video track for presenter");

                                        try
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddVideoTrack", video_track);
                                                  AppLog.Log("Set presenter video track");
                                        }
                                        catch
                                        {
                                                  AppLog.Log("Failed to set presenter video track");
                                        }
                                        RequestingMemberStream = false;
                                        RequestedMemebrStreamId = string.Empty;
                              }
                    }

                    private async void MeetServiceOnRecordingSessionToken(object? sender, RecordSessionTokenEventArgs e)
                    {
                              if (SHOULD_RECORD)
                              {
                                        await BlazorJS.InvokeVoidAsync("InitiateSession",e.Token);
                              }
                    }
                    
                    public void DismissMeetSessionHandlers()
                    {
                              MeetService.OnMemberTrackReady -= MeetServiceOnMemberTrackReady;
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
                                        await SetMemberAudioTrack(e.ParticipantId, e.Track);
                              }
                              else if (e.Kind == "video")
                              {
                                        if (e.ParticipantId == ViewModel.MeetingParticipant.Id || MemberPresenting != string.Empty)
                                        {
                                                  AppLog.Log($"[REC] Video track ready: {e.ParticipantId} {e.Track}");
                                                  await SetMemberVideoTrack(e.ParticipantId, e.Track);
                                        }
                              }

                              if (e.Kind == "video" && e.ParticipantId == RequestedMemebrStreamId)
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


                    public async Task StartRecordingSession() 
                    {
                              SHOULD_RECORD = true;
                              await MeetService.InvokeGetRecordingSessionToken();
                              await BlazorJS.InvokeVoidAsync("InitMixer");
                              await BlazorJS.InvokeVoidAsync("StartRecordingSession");
                    
                              ViewModel.IsRecording = true;
                    }
                    public async Task StopRecordingSession() 
                    {
                              await Task.Run( async () =>
                              {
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
                              await PresentUserStream();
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
                                        Message = $"Recording connection lost — reconnecting (attempt {attempt})…"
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
                                        Message = "Recording upload connection restored."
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
                              _jsPendingBytes = 0;
                              ViewModel.IsRecording = false;

                              OnRecordUploadComplete?.Invoke(this, EventArgs.Empty);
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

                    public async Task AddUserStreams(string userid, IJSObjectReference audioTrack, IJSObjectReference videoTrack)
                    {
                              UserId = userid;
                              await AddPeerStream(UserId, audioTrack, videoTrack);
                    }

                    public async Task UpdateUserVideoTrack(IJSObjectReference newTrack)
                    {
                             
                              if (MemberPresenting == UserId)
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
                              IJSObjectReference? audio_track = null;
                              IJSObjectReference? video_track = null;
                     
                              if (ParticipantStreams.TryGetValue(participant, out var existing))
                              {
                                        if (audioTrack is not null)
                                        {
                                                    await BlazorJS.InvokeAsync<IJSObjectReference>("AddAudioTrack",  audioTrack);
                                        }
                                        audio_track = audioTrack;
                                        video_track = existing.Item2;

                              }
                              else
                              {
                                     //   audioStream = await CreateStream(audioTrack, null);
                              }

                              ParticipantStreams[participant] = new(audio_track, video_track);
                              //await BlazorJS.InvokeVoidAsync("mergerAddStream", _jsMergerRef, audioStream);
                    }

                    public async Task SetMemberVideoTrack(string participant, IJSObjectReference videoTrack)
                    {
                              IJSObjectReference? audio_track = null;
                              IJSObjectReference? current_videotrack = null;

                              if (ParticipantStreams.TryGetValue(participant, out var existing))
                              {
                                        audio_track = existing.Item1;
                                        current_videotrack = existing.Item2;
                              }
                              Console.WriteLine($"[RECC] Requested Member stream {MemberPresenting}  == participant {participant}, is requesting ?{RequestingMemberStream}");
                              if (MemberPresenting == participant) 
                                        {
                                                  //AppLog.Log("Removing Main Video track");
                                                 // await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                                                  AppLog.Log("Adding Video track for presenter");
                                                  try
                                                  {
                                                            await BlazorJS.InvokeVoidAsync("AddVideoTrack", videoTrack);
                                                            AppLog.Log("Set presenter video track");
                                                  }
                                                  catch (Exception e)
                                                  {
                                                            AppLog.Log($"Failed to set presenter video track {e.Message} {e.InnerException.Message}");
                                                  }
                                                  MemberPresenting = participant;
                                                  RequestingMemberStream = false;
                                                  RequestedMemebrStreamId = string.Empty;
                                        }
                              ParticipantStreams[participant] = new(audio_track, videoTrack);
                              
                    }

                    public async Task ReplaceUserAudioTrack(IJSObjectReference newTrack)
                    {
                              if (!ParticipantStreams.TryGetValue(ViewModel.MeetingParticipant.Id, out var entry)) return;

                              var audiotrack = entry.Item1;
                              if (audiotrack is not null)
                              {
                                        await BlazorJS.InvokeVoidAsync("RemoveAudioTrack", audiotrack);
                              }

                              ParticipantStreams[ViewModel.MeetingParticipant.Id] = new(audiotrack, entry.Item2);
                              await BlazorJS.InvokeVoidAsync("AddAudioStream", newTrack);
                    }

                    public async Task ReplaceUserVideoTrack(IJSObjectReference newTrack)
                    {
                              if (!ParticipantStreams.TryGetValue(ViewModel.MeetingParticipant.Id, out var entry)) return;


                             ParticipantStreams[ViewModel.MeetingParticipant.Id] = new(entry.Item1, newTrack);
                              //await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                    }

                    public async Task AddPeerStream(string peerid, IJSObjectReference audioTrack, IJSObjectReference videoTrack)
                    {

                              AppLog.Log($"[REC] AddPeerStream {peerid}");
                              ParticipantStreams[peerid] = new(audioTrack, videoTrack);
                              try
                              {
                                        await BlazorJS.InvokeVoidAsync("AddAudioTrack", audioTrack);
                              }
                              catch { }
                              try 
                              {
                                        await BlazorJS.InvokeVoidAsync("AddVideoTrack", videoTrack);
                              }
                              catch { }
                    }


                    public async Task RemovePeerStream(string peerid)
                    {
                              if (!ParticipantStreams.TryGetValue(peerid, out var entry)) return;
                              ParticipantStreams.Remove(peerid);

                              if (entry.Item2 is not null)
                              {
                                        try
                                        {
                                                  AppLog.Log($"Removing video track for user id {peerid} from TrackMerger");
                                                  await BlazorJS.InvokeVoidAsync("RemoveAudioTrack", entry.Item2);
                                        }
                                        catch (Exception e)
                                        {
                                                  AppLog.Log($"Error removing audio track for user {peerid} {e!.Message}");
                                        }
                                        if (MemberPresenting == peerid) 
                                        {
                                                  if (entry.Item1 is not null)
                                                  {
                                                            try
                                                            {
                                                                      AppLog.Log($"Removing video track for user id {peerid} from TrackMerger");
                                                                      await BlazorJS.InvokeVoidAsync("RemoveVideoTrack", entry.Item2);
                                                            }
                                                            catch (Exception e)
                                                            {
                                                                      AppLog.Log($"Error removing video track for user {peerid} {e!.Message}");
                                                            }
                                                  } 
                                        }
                              }

                              if (peerid == MemberPresenting)
                                        try
                                        {
                                                  await PresentUserStream();
                                        }
                                        catch { }
                    }

                    private async Task ClearStreamExceptUser()
                    {
                              foreach (var id in ParticipantStreams.Keys.Where(k => k != UserId).ToList())
                                        await RemovePeerStream(id);
                    }

                  //  public async Task<IJSObjectReference> GetRecordingStream() =>await BlazorJS.InvokeAsync<IJSObjectReference>("mergerGetResult", _jsMergerRef);

                    public async Task PresentPeerStream(string peerid)
                    {
                              if (!_jsSocketOpen || !_jsRecorderRunning) return;
                              if (!ParticipantStreams.ContainsKey(peerid)) return;
                              //Console.WriteLine9
                              RequestingMemberStream = true;
                              RequestedMemebrStreamId = peerid;

                              /*       if (ParticipantStreams.TryGetValue(MemberPresenting, out var presenting) && presenting.Item2 is not null)
                                               await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
       */
                              var user = ParticipantStreams.Where(x => x.Key == peerid).FirstOrDefault();
                              AppLog.Log($"user is valid {user!.Value!.Item1 is null} {user!.Value!.Item2 is null}");
                              if (ParticipantStreams.TryGetValue(peerid, out var peer) && peer.Item2 is not null)
                              {
                                     //await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                                        try
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddVideoTrack", peer.Item2);
                                        }
                                        catch { }
                                        MemberPresenting = peerid;
                                        RequestingMemberStream = false;
                                        RequestedMemebrStreamId = string.Empty;
                              }
                              else 
                              {
                                        RequestingMemberStream = true;
                                        RequestedMemebrStreamId = peerid;
                                        AppLog.Log($"Requesting stream for user  {peerid}");
                              }
                    }

                    public async Task PresentPeerStream(string peerid, int width, int height)
                    {
                            
                              if (ParticipantStreams.TryGetValue(peerid, out var peer))
                              {
                                        try
                                        {
                                              //  await BlazorJS.InvokeVoidAsync("RemoveVideoTrack");
                                        }
                                        catch { }
                                        await BlazorJS.InvokeVoidAsync("AddVideoTrack",  peer.Item2);
                                        MemberPresenting = peerid;
                              }
                    }

                    public async Task PresentUserStream()
                    {
                            

                              if (ParticipantStreams.TryGetValue(UserId, out var user) && user.Item2 is not null)
                              {
                                        if (user.Item2 is not null)
                                        {
                                                 
                                                  await BlazorJS.InvokeVoidAsync("AddVideoTrack", user.Item2);
                                        }
                                        if (user.Item1 is not null)
                                        {
                                                  await BlazorJS.InvokeVoidAsync("AddAudioTrack", user.Item1);
                                        }
                                        MemberPresenting = UserId;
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
                    }
          }
}
