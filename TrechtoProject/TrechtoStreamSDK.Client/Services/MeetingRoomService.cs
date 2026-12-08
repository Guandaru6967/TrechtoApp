using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.IService;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using TrechtoStreamSDK.Client.ViewModels;
using TrechtoStreamSDK.Client.Services.EventArguments;

namespace TrechtoStreamSDK.Client.Services
{
          public class ParticipantModel 
          {
                    public ParticipantProducerTracks ProducerTracks { get; set; }
                    public string ParticipantId { get; set; } = string.Empty;
                    public bool IsVideoEnabled { get; set; } = false;
                    public bool IsAudioEnabled { get; set; } = false;
                    public bool Connected { get; set; }=false;
                    public bool Connecting { get; set; } = true;
          }

          public partial class MeetingRoomService
          {
                    public List<ChatMessageEntity> Messages { get; set; } = new List<ChatMessageEntity>();
                    public MeetingSession MeetingSession { get; set; } = new MeetingSession() { };
                    public MeetingParticipantEntity Participant { get; set; } = new MeetingParticipantEntity();
                    public bool IsLeavingMeeting { get; set; } = false;
                    // Keep an explicit leave in local UI state. The waiting-room component
                    // must not call GetMeetingConference again for this same meeting, because
                    // that call registers a new server-side waiting-room participant session.
                    public string ExplicitlyLeftMeetingId { get; private set; } = string.Empty;
                    private TaskCompletionSource<bool>? _waitingRoomRejoinRegistration;
                    public bool SkipWaitingRoomRegistration =>
                              !string.IsNullOrWhiteSpace(ExplicitlyLeftMeetingId) &&
                              string.Equals(ExplicitlyLeftMeetingId, MeetingVM?.Meeting.Id, StringComparison.Ordinal);
                    public void BeginMeetingRoute()
                    {
                              // A newly opened route (including reopening the same meeting URL)
                              // is a fresh admission attempt. Only the in-place waiting room shown
                              // immediately after Leave should suppress server registration.
                              ExplicitlyLeftMeetingId = string.Empty;
                    }
                    public string BaseUrl { get; set; } = string.Empty;
                    HubConnection? connection;
                    MeetingViewModel? MeetingVM { get; set; }
                    IJSRuntime JSRuntime { get; set; }
                    public IJSObjectReference? CameraStream { get; set; }
                    public IJSObjectReference? ScreenStream { get; set; }

                    public IJSObjectReference? CameraVideoTrack { get; set; }
                    public IJSObjectReference? MicAudioTrack { get; set; }

                    public IJSObjectReference? ScreenVideoTrack { get; set; }
                    public IJSObjectReference? ScreenAudioTrack { get; set; }

                    public int Width { get; set; }

                    public int Height { get; set; }

                    public string RecordingSessionToken { get; set; } = string.Empty;

                    DotNetObjectReference<MeetingRoomService> MeetingRoomServiceJSRef { get; set; }

                    public void LoadJS( IJSRuntime JS)
                    {
                              JSRuntime = JS;
                              MeetingRoomServiceJSRef=DotNetObjectReference.Create(this);
                    }

                    public void ClearOtherParticipantTracks() 
                    {
                              foreach(var memberTrack in MeetingVM!.MemberTracks.Where(x=>x.ParticipantId==MeetingVM.MeetingParticipant.Id).ToList()) 
                              {
                                        MeetingVM!.MemberTracks.Remove(memberTrack);
                              }
                    }

                    public async Task LoadServiceJSRef()
                    {
            
                             await JSModule!.InvokeVoidAsync("LoadMeetingRoomService", MeetingRoomServiceJSRef);
                              await RegisterNetworkEvents();


                    }

                    [DynamicDependency(nameof(MeetingRoomService))]
                    public MeetingRoomService(MeetingViewModel meetingVM) 
                    {
                              MeetingVM = meetingVM;
                    }

                    public async Task ConnectToServer(string authToken) 
                    {

                              var hubUrl = BaseUrl + HubRoutes.MeetingManager;
                              AppLog.Log(hubUrl);
                              connection = new HubConnectionBuilder().WithUrl(hubUrl, options =>
                              {
                                        options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;

                                        //var appViewModel = Application.Current.BindingContext as ApplicationViewModel;
                                        //AppLog.Log($"AuthToken : , {AuthJwtToken}");

                                        //options.AccessTokenProvider = () => Task.FromResult(authToken);
                              }).WithAutomaticReconnect().Build();
                              //WithAutomaticReconnect(Enumerable.Range(0,15).Select(x=>TimeSpan.FromMilliseconds((1+x)*750 )).ToArray()).Build();
                            //  connection.KeepAliveInterval = TimeSpan.FromSeconds(10);
                              //connection.ServerTimeout = TimeSpan.FromSeconds(20);
                              SetupHandlers();
                              connection.Closed += ConnectionClosed;
                              connection.Reconnecting += ConnectionReconnecting;
                              connection.Reconnected += ConnectionReconnected;
                             
                              await connection.StartAsync();
                              AppLog.Log($"Connection parameters :  {connection.KeepAliveInterval} value :  {connection.ServerTimeout}");
                    }

                    string RouterRtpCapabilites = string.Empty;

                    bool IsDeviceLoaded { get; set; } = false;

                    bool SendTransportAvailable { get; set; } = false;
                    bool RecvTransportAvailable { get; set; } = false;

                    bool VideoProducerAvailable { get; set; } = false;
                    bool ScreenVideoProducerAvailable { get; set; } = false;
                    public bool IsScreenSharing => MeetingVM?.MeetingParticipant.Screen == true && ScreenVideoProducerAvailable;
                    private readonly HashSet<string> ConsumerProducerRequests = new();
                    private readonly Dictionary<string, int> ConsumerProducerRetryCounts = new();
                    private readonly object ConsumerProducerRequestsLock = new();
                    private readonly Dictionary<string, ProducerAvailableEventResponse> PendingProducerAnnouncements = new(StringComparer.Ordinal);
                    private readonly object PendingProducerAnnouncementsLock = new();
             
                    //Dictionary<string, string> StreamProduceIds = new Dictionary<string, string>() { {"camera","" },{"mic","" },{ "screen" ,""},{"screen-audio","" } };
                   
                    public async Task SendStreams() 
                    {

                    }
                    public async Task LoadParticipantStreams() 
                    {

                    }
                    public async Task OnHostLeaveFunction() 
                    {
                              await CloseAllConsumers();

                              await ClearMeetingProperties();

                              await CloseScreenVideoTrack();
                              await CloseCameraVideoTrack();
                              await CloseAllProducers();

                              OnMeetingLoaded?.Invoke(this,  EventArgs.Empty);
                    }

                    // Screen sharing replaces the existing mediasoup video producer's track,
                    // so no new ProducerAvailable notification is guaranteed. Reconcile that
                    // producer's screen metadata from the authoritative presenter event instead.
                    private void UpdateVideoProducerScreenState(string participantId, bool isScreen)
                    {
                              if (MeetingVM is null || string.IsNullOrWhiteSpace(participantId)) return;

                              var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == participantId);
                              var producerId = member?.ProducerTracks?.VideoProducerId;
                              if (string.IsNullOrWhiteSpace(producerId))
                              {
                                        producerId = MeetingVM.MemberTracks.LastOrDefault(x =>
                                                  x.ParticipantId == participantId &&
                                                  string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase))?.ProducerId;
                              }
                              if (string.IsNullOrWhiteSpace(producerId)) return;

                              _producerIsScreen[producerId] = isScreen;
                              var existingTrack = MeetingVM.MemberTracks.LastOrDefault(x =>
                                        x.ParticipantId == participantId &&
                                        x.ProducerId == producerId &&
                                        string.Equals(x.Kind, "video", StringComparison.OrdinalIgnoreCase));
                              if (existingTrack is null || existingTrack.IsScreen == isScreen) return;

                              existingTrack.IsScreen = isScreen;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                              {
                                        Kind = "video",
                                        ParticipantId = participantId,
                                        ProducerId = producerId,
                                        IsScreen = isScreen,
                                        Track = existingTrack.TrackJSObject
                              });
                    }

                    public void SetupHandlers()
                    {
                              connection!.On("HostFirstAdmissionBlocked", () =>
                              {
                                        if (MeetingVM is not null)
                                        {
                                                  MeetingVM.IsWaitingRoom = true;
                                                  MeetingVM.IsHostWaiting = true;
                                                  MeetingVM.IsJoining = false;
                                                  AppLog.Log("Host-first admission blocked; participant remains in the waiting room.");
                                                  OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        }
                              });

                              connection.On("HostFirstHostAvailable", () =>
                              {
                                        if (MeetingVM is null || !MeetingVM.Meeting.IsHostFirstProtocol)
                                        {
                                                  return;
                                        }

                                        // The server emits this only after the host has been admitted.
                                        // Waiting-room users stay on the admission page; admitted users
                                        // leave the full-screen host-wait gate and reattach their retained tracks.
                                        MeetingVM.IsHostWaiting = false;
                                        AppLog.Log(MeetingVM.IsWaitingRoom
                                                  ? "Host joined; participants in the waiting room may now join."
                                                  : "Host returned; restoring the admitted meeting view.");
                                        OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              });

                              connection.On("HostFirstHostUnavailable", () =>
                              {
                                        if (MeetingVM is null || !MeetingVM.Meeting.IsHostFirstProtocol ||
                                            string.Equals(MeetingVM.MeetingParticipant.Id, MeetingVM.Meeting.HostId, StringComparison.Ordinal))
                                        {
                                                  return;
                                        }

                                        // This signal is sent to the active meeting group as well as the
                                        // pre-admission group. Do not tear down consumers/transports: the
                                        // UI is replaced by an opaque gate, removing all audio/video sinks.
                                        MeetingVM.IsHostWaiting = true;
                                        AppLog.Log(MeetingVM.IsWaitingRoom
                                                  ? "Host is away; participants remain in the waiting room."
                                                  : "Host is away; replacing the meeting UI with the waiting screen.");
                                        OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              });

                              /* connection.On<HostJoinedResponse>(ClientMethods.ReceiveHostJoined, async response => 
                               {

                               });*/
                              connection!.On<ProducerClosedResponse>(ClientMethods.ReceiveUserProducerClosed, async response =>
                              {
                                        /*   if (response.Kind == "video") 
                                           {

                                           }*/
                              });
                              connection.On<SessionRestoreResponse>(ClientMethods.ReceiveMemberRestore, async response =>
                              {
                                        if (MeetingVM.JoinedParticipants.Select(x => x.UserId).Contains(response.MemberId))
                                        {
                                                  //await 
                                        }
                              });
                              connection.On<ClientConsumerRtpResponse>(ClientMethods.ReceiveConsumerParameters, async response =>
                              {
                                        AppLog.Log($"Received consumer params {JsonSerializer.Serialize(response)}");
                                        try
                                        {
                                                  await CreateConsumerAsync(response.ParticipantId, response.Kind, response.ConsumerId, response.ProducerId, response.RtpParameters);
                                        }
                                        catch (Exception error)
                                        {
                                                  AppLog.Log($"Browser failed to create consumer {response.ConsumerId} for producer {response.ProducerId}: {error.Message}");
                                                  // Report browser-side consume failures as well as SFU failures. The bounded
                                                  // retry handler removes the pending producer marker and requests it again.
                                                  try
                                                  {
                                                            if (MeetingVM is not null && connection?.State == HubConnectionState.Connected)
                                                            {
                                                                      await connection.InvokeAsync("ConsumerCreationFailed", new
                                                                      {
                                                                                MeetingId = MeetingVM.Meeting.Id,
                                                                                ParticipantId = MeetingVM.MeetingParticipant.Id,
                                                                                ProducerId = response.ProducerId,
                                                                                MemberId = response.ParticipantId,
                                                                                Kind = response.Kind
                                                                      });
                                                            }
                                                  }
                                                  catch (Exception reportError)
                                                  {
                                                            AppLog.Log($"Could not report browser consumer failure: {reportError.Message}");
                                                  }
                                        }
                              });
                              /*  connection.On<SendMessageResponse>(ClientMethods.ReceiveMessage,response => 
                                {
                                          ChatMessages.Add(new ChatMessageEntity 
                                          {
                                                    Id=response.Id,
                                                    ChatRoomId=response.ChatRoomId,
                                                    Message=response.Message,
                                                    SenderName=response.SenderUserName,
                                                    TimeStamp=response.TimeStamp,
                                                    SenderId=response.SenderId
                                          });
                                });*/
                              connection.On<ProducerAvailableEventResponse>(ClientMethods.ReceiveProducerAvailable, async response =>
                              {
                                        if (MeetingVM is null ||
                                            string.IsNullOrWhiteSpace(response.ParticipantId) ||
                                            string.IsNullOrWhiteSpace(response.ProducerId))
                                        {
                                                  return;
                                        }

                                        // Preserve the screen-share flag before creating the consumer; the
                                        // consumer callback may execute while other SignalR callbacks overlap.
                                        _producerIsScreen[response.ProducerId] = response.IsScreen;

                                        // A new producer can be broadcast just before the member-joined
                                        // notification reaches this client. Keep it instead of dropping it.
                                        var joinedParticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                        if (member is null)
                                        {
                                                  member = new ParticipantModel
                                                  {
                                                            ParticipantId = response.ParticipantId,
                                                            IsAudioEnabled = joinedParticipant?.Mic ?? response.Kind == "audio",
                                                            IsVideoEnabled = joinedParticipant is not null
                                                                      ? joinedParticipant.Camera || joinedParticipant.Screen
                                                                      : response.Kind == "video",
                                                            Connected = false,
                                                            Connecting = true,
                                                            ProducerTracks = new ParticipantProducerTracks { ParticipantId = response.ParticipantId }
                                                  };
                                                  MeetingVM.Participants.Add(member);
                                        }
                                        member.ProducerTracks ??= new ParticipantProducerTracks { ParticipantId = response.ParticipantId };
                                        member.ProducerTracks.ParticipantId = response.ParticipantId;
                                        if (response.Kind == "audio")
                                        {
                                                  if (member.ProducerTracks.AudioProducerId != response.ProducerId &&
                                                            member.ProducerTracks.SecondaryAudioProducerId != response.ProducerId)
                                                  {
                                                            if (string.IsNullOrWhiteSpace(member.ProducerTracks.AudioProducerId))
                                                                      member.ProducerTracks.AudioProducerId = response.ProducerId;
                                                            else if (string.IsNullOrWhiteSpace(member.ProducerTracks.SecondaryAudioProducerId))
                                                                      member.ProducerTracks.SecondaryAudioProducerId = response.ProducerId;
                                                  }
                                        }
                                        else if (response.Kind == "video")
                                        {
                                                  member.ProducerTracks.VideoProducerId = response.ProducerId;
                                                  if (joinedParticipant is not null)
                                                            member.IsVideoEnabled = joinedParticipant.Camera || joinedParticipant.Screen;
                                        }

                                        OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        if (!RecvTransportAvailable)
                                        {
                                                  lock (PendingProducerAnnouncementsLock)
                                                  {
                                                            PendingProducerAnnouncements[response.ProducerId] = response;
                                                  }
                                                  AppLog.Log($"Queued producer {response.ProducerId} from participant {response.ParticipantId}; receive transport is not ready yet.");
                                                  return;
                                        }

                                        try
                                        {
                                                  var rtpCapabilities = await GetRtpCapabilites();
                                                  if (string.IsNullOrWhiteSpace(rtpCapabilities))
                                                  {
                                                            AppLog.Log($"Cannot consume producer {response.ProducerId}: receiver RTP capabilities are unavailable.");
                                                            return;
                                                  }
                                                  await InvokeCreateConsumer(response.ParticipantId, rtpCapabilities, response.ProducerId, response.Kind);
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Could not request consumer for producer {response.ProducerId}: {exception.Message}");
                                        }
                              });
                              connection.On<MemberStreamToggleResponse>(ClientMethods.ReceiveMemberTrackToggle, response =>
                              {
                                        var participant = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                        AppLog.Log($"participant is null @ReceiveMemberTrackToggle {participant is null} {JsonSerializer.Serialize(response)}");
                                        if (participant is not null)
                                        {
                                                  participant.IsAudioEnabled = response.Audio;
                                                  participant.IsVideoEnabled = response.Video;
                                                  var meetingparticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                  if (meetingparticipant is not null)
                                                  {
                                                            meetingparticipant.Camera = participant.IsVideoEnabled;
                                                            meetingparticipant.Mic = participant.IsAudioEnabled;
                                                  }
                                                  AppLog.Log($"Toggling participant streams.... {JsonSerializer.Serialize(participant)}");
                                                  OnMemberStreamToggle?.Invoke(this, new EventArgs());
                                                  OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        }
                              });
                              connection.On<MemberJoinedResponse>(ClientMethods.ReceiveMemberJoined, async response =>
                              {
                                        AppLog.Log($"Member Joined {response.Participant.Id} {JsonSerializer.Serialize(MeetingVM.Meeting)}");
                                        if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(response.Participant.Id) == false)
                                        {
                                                  MeetingVM.JoinedParticipants.Add(response.Participant);
                                        }

                                        var member = response.Participant;

                                        if (MeetingVM.Participants.Where(x => x.ParticipantId == member.Id).Any() == false)
                                        {
                                                  MeetingVM.Participants.Add(new ParticipantModel { ParticipantId = member.Id, IsAudioEnabled = member.Mic, IsVideoEnabled = member.Camera, ProducerTracks = new ParticipantProducerTracks() { ParticipantId = member.Id } });
                                        }

                                        /*
                                        * Invoke OnHostJoined
                                        */
                                        if (response.Participant.Id == MeetingVM.Meeting.HostId && MeetingVM.IsHostWaiting)
                                        {
                                                  // Waiting-for-host participants now already have live transports.
                                                  // Do not tear them down and rejoin when the host arrives: add the
                                                  // host to the same room and let producer notifications create the
                                                  // missing consumers, avoiding a second media blackout.
                                                  MeetingVM.IsHostWaiting = false;
                                                  AppLog.Log("Host joined; keeping the existing live transports and media tracks.");
                                                  OnHostJoined?.Invoke(this, EventArgs.Empty);
                                        }



                                        OnMemberJoined?.Invoke(this, new ParticipantJoinedArgs { ParticipantId = response.Participant.Id, ParticipantUserName = response.Participant.UserName });

                              });

                              connection.On<MemberLeftResponse>(ClientMethods.ReceiveParticipantLeft, async response =>
                              {
                                        string username = string.Empty;
                                        if (MeetingVM!.MeetingParticipant.Id == response.ParticipantId)
                                        {
                                                  return;
                                        }


                                        if (MeetingVM.Meeting.IsHostFirstProtocol)
                                        {
                                                  if (response.ParticipantId == MeetingVM.Meeting.HostId)
                                                  {
                                                            AppLog.Log($"Host left meeting {MeetingVM.Meeting.Id}; keeping peer-to-peer SFU room active while participants wait.");
                                                            var hostMemberTracks = MeetingVM.MemberTracks.Where(x => x.ParticipantId == response.ParticipantId).ToList();
                                                            foreach (var hostTrack in hostMemberTracks)
                                                            {
                                                                      MeetingVM.MemberTracks.Remove(hostTrack);
                                                                      try { await CloseConsumer(hostTrack.ProducerId); } catch { }
                                                                      try { await hostTrack.TrackJSObject.DisposeAsync(); } catch { }
                                                                      lock (ConsumerProducerRequestsLock)
                                                                      {
                                                                                ConsumerProducerRequests.Remove(hostTrack.ProducerId);
                                                                                ConsumerProducerRetryCounts.Remove(hostTrack.ProducerId);
                                                                      }
                                                            }
                                                            MeetingVM.JoinedParticipants.RemoveAll(x => x.Id == response.ParticipantId);
                                                            MeetingVM.Participants.RemoveAll(x => x.ParticipantId == response.ParticipantId);
                                                            MeetingVM.IsHostWaiting = true;
                                                            OnHostLeft?.Invoke(this, EventArgs.Empty);
                                                            OnMemberLeft?.Invoke(this, new ParticipantLeftArgs { ParticipantId = response.ParticipantId, ParticipantUserName = string.Empty, Reason = response.Reason });
                                                            OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                                            return;
                                                  }
                                                  /*     if (MeetingVM.MeetingParticipant.Id != MeetingVM.Meeting.HostId) 
                                                       {

                                                                 MeetingVM.IsHostWaiting = true;
                                                                 await OnHostLeaveFunction();
                                                                 //  await CloseAllProducers();


                                                       }*/
                                        }
                                        if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(response.ParticipantId))
                                        {
                                                  var member = MeetingVM!.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                  if (member is not null)
                                                  {
                                                            MeetingVM!.JoinedParticipants.Remove(member);
                                                            username = member.UserName;
                                                  }

                                        }
                                        if (MeetingVM.Participants.Select(x => x.ParticipantId).Contains(response.ParticipantId))
                                        {
                                                  var participant = MeetingVM!.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                                  if (participant is not null)
                                                  {
                                                            MeetingVM.Participants.Remove(participant);
                                                  }
                                        }
                                        if (MeetingVM.MemberTracks.Select(x => x.ParticipantId).Contains(response.ParticipantId))
                                        {
                                                  var tracks = MeetingVM.MemberTracks.Where(x => x.ParticipantId == response.ParticipantId).ToList();

                                                  if (tracks is not null)
                                                  {
                                                            foreach (var track in tracks)
                                                            {
                                                                      if (track.TrackJSObject is not null)
                                                                      {
                                                                                await track.TrackJSObject.DisposeAsync();
                                                                      }
                                                                      MeetingVM.MemberTracks.Remove(track);


                                                            }

                                                  }
                                        }
                                        if (response.ParticipantId == MeetingVM.Meeting.HostId)
                                        {
                                                  OnHostLeft?.Invoke(this, EventArgs.Empty);
                                        }



                                        OnMemberLeft?.Invoke(this, new ParticipantLeftArgs() { ParticipantId = response.ParticipantId, ParticipantUserName = username, Reason = response.Reason });
                              });

                              connection.On<RouterRtpCapabilitiesResponse>(ClientMethods.ReceiveRouterRtpCapabilities, async response =>
                              {
                                        if (string.IsNullOrWhiteSpace(response.RouterRtpCapabilities))
                                        {
                                                  AppLog.Log("Ignoring empty router RTP capabilities; waiting for the SFU router.");
                                                  return;
                                        }

                                        AppLog.Log("Received Router rtp capabilities");
                                        AppLog.Log($"JSModule is null : {JSModule is null} {RouterRtpCapabilites == string.Empty} {JSModule}");
                                        // Host-first controls admission/host status, not whether peers can
                                        // establish their transports while waiting. Keep media setup alive.
                                        if (RouterRtpCapabilites == string.Empty)
                                        {
                                                  RouterRtpCapabilites = response.RouterRtpCapabilities;
                                                  AppLog.Log(111);
                                                  await LoadDeviceAsync(response.RouterRtpCapabilities);
                                                  IsDeviceLoaded = true;
                                                  AppLog.Log(222);
                                                  //Create send and recv transports
                                                  await InvokeCreateRecvTransport();
                                                  AppLog.Log(333);
                                                  await InvokeCreateSendTransport();

                                        }

                              });

                              // Fallback acknowledgement uses the meeting group. It covers the race where
                              // producer registration succeeds on the SFU but the targeted response is sent
                              // to an old SignalR connection during reconnect. Correlation IDs are unique, so
                              // other members safely ignore the acknowledgement.
                              connection.On<MemberProduceSuccess>("ProducerRegistrationAcknowledged", async response =>
                              {
                                        if (string.IsNullOrWhiteSpace(response.RequestId) || JSModule is null) return;
                                        try
                                        {
                                                  await JSModule.InvokeVoidAsync("ResolveProducerRequest", response.RequestId, response.ProducerId);
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Could not resolve producer request {response.RequestId} from group acknowledgement: {exception.Message}");
                                        }
                              });

                              connection.On<ProducerRegistrationFailureResponse>("ProducerRegistrationFailed", async response =>
                              {
                                        if (string.IsNullOrWhiteSpace(response.RequestId) || JSModule is null) return;
                                        try
                                        {
                                                  await JSModule.InvokeVoidAsync("ResolveProducerRequest", response.RequestId, string.Empty, response.Error);
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Could not report producer request failure {response.RequestId} to JavaScript: {exception.Message}");
                                        }
                              });

                              connection.On<MemberProduceSuccess>(ClientMethods.ProducerSuccess, async response =>
                              {
                                        if (!string.IsNullOrWhiteSpace(response.RequestId))
                                        {
                                                  AppLog.Log($"Received producer registration acknowledgement for request {response.RequestId}: producer {response.ProducerId}.");
                                                  await JSModule!.InvokeVoidAsync("ResolveProducerRequest", response.RequestId, response.ProducerId);
                                        }

                                        if (response.IsAudio)
                                        {
                                                  if (response.IsScreen)
                                                  {
                                                            if (MeetingVM!.UserProducerState.IsSecondaryAudioInitiated)
                                                            {
                                                                      MeetingVM!.UserProducerState.AudioProducerId = response.ProducerId;
                                                                      MeetingVM!.UserProducerState.IsAudioConnected = true;
                                                            }
                                                  }
                                                  else
                                                  {
                                                            if (MeetingVM!.UserProducerState.IsAudioInitiated)
                                                            {
                                                                      MeetingVM!.UserProducerState.AudioProducerId = response.ProducerId;
                                                                      MeetingVM!.UserProducerState.IsAudioConnected = true;
                                                            }
                                                  }
                                        }
                                        else
                                        {
                                                  if (MeetingVM!.UserProducerState.IsVideoInitiated)
                                                  {
                                                            MeetingVM.UserProducerState.VideoProducerId = response.ProducerId;
                                                            MeetingVM.UserProducerState.IsVideoConnected = true;
                                                  }
                                        }

                                        OnUserTracksConnected?.Invoke(this, new EventArgs());
                              });
                              /* connection.On<ProducerClosedResponse>(ClientMethods.ReceiveProducerClosed,async response=>
                               {
                                         await RecreateSimilarProducer(response.ProducerId);
                               });*/
                              connection.On<ConsumerFailedResponse>(ClientMethods.ReceiveConsumerFailed, async response =>
                              {
                                        // Retry with the producer ID from the failure payload, not the
                                        // participant/member ID. Those are different mediasoup IDs.
                                        if (MeetingVM is null || string.IsNullOrWhiteSpace(response.ProducerId) ||
                                            string.IsNullOrWhiteSpace(response.MemberId) || string.IsNullOrWhiteSpace(response.Kind))
                                        {
                                                  AppLog.Log("Cannot retry consumer: the failure payload is missing participant, producer, or kind.");
                                                  return;
                                        }

                                        var mayRetry = false;
                                        lock (ConsumerProducerRequestsLock)
                                        {
                                                  ConsumerProducerRequests.Remove(response.ProducerId);
                                                  ConsumerProducerRetryCounts.TryGetValue(response.ProducerId, out var priorRetries);
                                                  if (priorRetries < 1)
                                                  {
                                                            ConsumerProducerRetryCounts[response.ProducerId] = priorRetries + 1;
                                                            mayRetry = true;
                                                  }
                                        }
                                        if (!mayRetry)
                                        {
                                                  AppLog.Log($"Consumer creation already failed once for producer {response.ProducerId}; awaiting a new producer/transport event instead of retrying indefinitely.");
                                                  return;
                                        }
                                        try
                                        {
                                                  var rtpCapabilities = await GetRtpCapabilites();
                                                  if (!string.IsNullOrWhiteSpace(rtpCapabilities))
                                                  {
                                                            await InvokeCreateConsumer(response.MemberId, rtpCapabilities, response.ProducerId, response.Kind);
                                                  }
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Consumer retry failed for producer {response.ProducerId}: {exception.Message}");
                                        }
                              });

                              connection.On<ProducerUnavailableResponse>(ClientMethods.ReceiveProducerUnavailable, async response =>
                               {
                                         var producerWasScreen = !string.IsNullOrWhiteSpace(response.ProducerId) &&
                                                   _producerIsScreen.TryGetValue(response.ProducerId, out var knownScreen) && knownScreen;
                                         if (!string.IsNullOrWhiteSpace(response.ProducerId))
                                         {
                                                   _producerIsScreen.TryRemove(response.ProducerId, out _);
                                         }
                                         var participant = MeetingVM!.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                         if (participant is null)
                                         {
                                                   return;
                                         }
                                         var tracks = participant.ProducerTracks;
                                         var videoProducerStopped = tracks?.VideoProducerId == response.ProducerId;
                                         var audioProducerStopped = tracks?.AudioProducerId == response.ProducerId ||
                                                   tracks?.SecondaryAudioProducerId == response.ProducerId;
                                         if (videoProducerStopped)
                                         {
                                                   tracks!.VideoProducerId = string.Empty;
                                                   var joinedParticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                   var stoppedScreenShare = producerWasScreen || joinedParticipant?.Screen == true;
                                                   if (joinedParticipant is not null)
                                                   {
                                                             if (stoppedScreenShare) joinedParticipant.Screen = false;
                                                             else joinedParticipant.Camera = false;
                                                             participant.IsVideoEnabled = joinedParticipant.Camera || joinedParticipant.Screen;
                                                   }
                                                   else
                                                   {
                                                             participant.IsVideoEnabled = false;
                                                   }

                                                   // If a share ends without its presenter-toggle message reaching
                                                   // this client, still remove it from the presenter stack so the
                                                   // previous active sharer (or the recorder's own camera) returns.
                                                   if (stoppedScreenShare)
                                                   {
                                                             OnMemberPresenting?.Invoke(this, new ParticipantPresentingArgs
                                                             {
                                                                       ParticipantId = response.ParticipantId,
                                                                       ToggleAction = false
                                                             });
                                                   }
                                         }
                                         if (tracks is not null && audioProducerStopped)
                                         {
                                                   if (tracks.AudioProducerId == response.ProducerId)
                                                   {
                                                              tracks.AudioProducerId = string.Empty;
                                                   }
                                                   if (tracks.SecondaryAudioProducerId == response.ProducerId)
                                                   {
                                                              tracks.SecondaryAudioProducerId = string.Empty;
                                                   }
                                                   if (string.IsNullOrEmpty(tracks.AudioProducerId) &&
                                                              string.IsNullOrEmpty(tracks.SecondaryAudioProducerId))
                                                   {
                                                              participant.IsAudioEnabled = false;
                                                              var member = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                              if (member is not null)
                                                              {
                                                                        member.Mic = false;
                                                              }
                                                   }
                                         }
                                         var memberTrack = MeetingVM.MemberTracks.FirstOrDefault(x => x.ProducerId == response.ProducerId);
                                         if (memberTrack is not null)
                                         {
                                                   MeetingVM.MemberTracks.Remove(memberTrack);
                                         }
                                         await CloseConsumer(response.ProducerId);
                                         lock (ConsumerProducerRequestsLock)
                                         {
                                                   ConsumerProducerRequests.Remove(response.ProducerId);
                                                   ConsumerProducerRetryCounts.Remove(response.ProducerId);
                                         }
                                         OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                               });

                              connection.On<ClientTransportParamsResponse>(ClientMethods.TransportParameters, async response =>
                              {
                                        AppLog.Log($"Received Transport params in Client : {JsonSerializer.Serialize(response)}");
                                        await ProcessTransportParamsAsync(response.IsReceiver, response.Params.TransportParameters);
                                        /*    if (SendTransportAvailable) 
                                            {
                                                      await StreamUserMedia();
                                                      AppLog.Log("Streaming user media....");
                                                     // await StreamScreenMedia();
                                            }
                                            if (RecvTransportAvailable) 
                                            {
                                                      await InvokeGetParticipantProducers();
                                                      AppLog.Log("Streaming screen media....");
                                            }*/

                              });

                              connection.On<MemberScreenPresentResponse>(ClientMethods.ReceiveMemberPresent, response =>
                              {
                                        var participant = MeetingVM!.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        if (participant is not null)
                                        {
                                                  participant.Screen = response.Action;
                                        }

                                        var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                        if (member is not null)
                                        {
                                                  member.IsVideoEnabled = response.Action || participant?.Camera == true;
                                        }

                                        // A screen share commonly uses producer.replaceTrack(), retaining the
                                        // camera producer ID and its original IsScreen=false metadata. Update the
                                        // existing consumer track when spotlight/presenter state changes.
                                        UpdateVideoProducerScreenState(response.ParticipantId, response.Action);
                                        OnMemberPresenting?.Invoke(this, new ParticipantPresentingArgs() { ToggleAction = response.Action, ParticipantId = response.ParticipantId });
                              });

                              connection.On<ParticipantProducerResponse>(ClientMethods.ReceiveMemberProducer, async response =>
                              {
                                        AppLog.Log($"Received producer params for participant {response.ParticipantId}: {JsonSerializer.Serialize(response)}");
                                        if (MeetingVM!.MeetingParticipant.Id == response.ParticipantId || !MeetingVM.OnMemberProducerRequest)
                                        {
                                                  return;
                                        }
                                        if (MeetingVM.ParticipantIdProducerRequested == response.ParticipantId)
                                        {
                                                  MeetingVM.OnMemberProducerRequest = false;
                                                  MeetingVM.ParticipantIdProducerRequested = string.Empty;
                                                  var listing = MeetingVM.MemberTracks.Where(x => x.ParticipantId == response.ParticipantId).ToList();
                                                  foreach (var track in listing)
                                                  {
                                                            if (track.TrackJSObject is not null)
                                                            {
                                                                      await track.TrackJSObject.DisposeAsync();
                                                            }
                                                            MeetingVM.MemberTracks.Remove(track);
                                                  }
                                                  var rtpCapabilities = await GetRtpCapabilites();
                                                  if (rtpCapabilities is null)
                                                  {
                                                            AppLog.Log("[Error] Rtp capabilities are unavailable when creating a consumer.");
                                                            return;
                                                  }
                                                  // The producer-details response can race the participant-joined
                                                  // event. Ensure the participant model exists before recording producer IDs.
                                                  var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                                  var joinedParticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                  var producerTracks = new ParticipantProducerTracks
                                                  {
                                                            ParticipantId = response.ParticipantId,
                                                            AudioProducerId = response.AudioProduceId ?? string.Empty,
                                                            SecondaryAudioProducerId = response.SecondaryAudioProduceId ?? string.Empty,
                                                            VideoProducerId = response.VideoProduceId ?? string.Empty,
                                                  };
                                                  if (member is null)
                                                  {
                                                            member = new ParticipantModel
                                                            {
                                                                      ParticipantId = response.ParticipantId,
                                                                      IsAudioEnabled = joinedParticipant?.Mic ?? !string.IsNullOrWhiteSpace(producerTracks.AudioProducerId),
                                                                      IsVideoEnabled = joinedParticipant is not null
                                                                                ? joinedParticipant.Camera || joinedParticipant.Screen
                                                                                : !string.IsNullOrWhiteSpace(producerTracks.VideoProducerId),
                                                                      Connected = false,
                                                                      Connecting = true,
                                                                      ProducerTracks = producerTracks
                                                            };
                                                            MeetingVM.Participants.Add(member);
                                                  }
                                                  else
                                                  {
                                                            member.ProducerTracks = producerTracks;
                                                            if (joinedParticipant is not null)
                                                            {
                                                                      member.IsAudioEnabled = joinedParticipant.Mic;
                                                                      member.IsVideoEnabled = joinedParticipant.Camera || joinedParticipant.Screen;
                                                            }
                                                  }

                                                  if (!string.IsNullOrWhiteSpace(response.AudioProduceId))
                                                  {
                                                            AppLog.Log($"Requesting audio consumer for response {response.ParticipantId}");
                                                            await InvokeCreateConsumer(response.ParticipantId, rtpCapabilities, response.AudioProduceId, "audio");
                                                  }
                                                  if (!string.IsNullOrWhiteSpace(response.SecondaryAudioProduceId))
                                                  {
                                                            AppLog.Log($"Requesting secondary audio consumer for response {response.ParticipantId}");
                                                            await InvokeCreateConsumer(response.ParticipantId, rtpCapabilities, response.SecondaryAudioProduceId, "audio");
                                                  }
                                                  if (!string.IsNullOrWhiteSpace(response.VideoProduceId))
                                                  {
                                                            // Producer snapshots omit IsScreen. At join/start-recording time the
                                                            // participant's Screen flag is the only reliable way to classify a
                                                            // producer that was already active before this client subscribed.
                                                            _producerIsScreen[response.VideoProduceId] = joinedParticipant?.Screen == true;
                                                            AppLog.Log($"Requesting video consumer for response {response.ParticipantId}, screen={joinedParticipant?.Screen == true}");
                                                            await InvokeCreateConsumer(response.ParticipantId, rtpCapabilities, response.VideoProduceId, "video");
                                                  }

                                        }

                              });

                              connection.On<MeetingUpdateResponse>(ClientMethods.ReceiveMeetingUpdate, async response =>
                              {
                                        AppLog.Log($"Received meeting update : {JsonSerializer.Serialize(response)}");

                                        //Update message list
                                         response.ChatMessages.ForEach(message => 
                                        {
                                                  if (MeetingSession.Messages.Select(x => x.Id).Contains(message.Id) ==false) 
                                                  {
                                                            MeetingSession.Messages.Add(message);
                                                  }
                                        });


                                        if (MeetingVM.Meeting.HostId != MeetingVM.MeetingParticipant.Id &&
                                            MeetingVM.Meeting.IsHostFirstProtocol &&
                                            !response.Participants.Any(x => x.Id == MeetingVM.Meeting.HostId))
                                        {
                                                  // Do not unload peer media while the host is absent. Participants
                                                  // in the lobby can still see and hear one another; admission state
                                                  // is handled separately from media transport lifetime.
                                                  MeetingVM.IsHostWaiting = true;
                                                  OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        }
                              });

                              connection.On<MembersStreamProducersResponse>(ClientMethods.ReceiveMeetingProducers, async response =>
                              {
                                        AppLog.Log($"Users producing tracks are: {JsonSerializer.Serialize(response)}");
                                        var remoteProducers = (response.ParticipantProducers ?? new List<ParticipantProducerResponse>())
                                                  .Where(x => x.ParticipantId != MeetingVM.MeetingParticipant.Id)
                                                  .ToList();

                                        try
                                        {
                                                  var rtpCapabilities = remoteProducers.Count > 0 ? await GetRtpCapabilites() : null;
                                                  if (remoteProducers.Count > 0 && string.IsNullOrWhiteSpace(rtpCapabilities))
                                                  {
                                                            AppLog.Log("Initial consumer discovery could not start because RTP capabilities are unavailable.");
                                                            return;
                                                  }

                                                  foreach (var remote in remoteProducers)
                                                  {
                                                            var joinedParticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == remote.ParticipantId);
                                                            var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == remote.ParticipantId);
                                                            var tracks = new ParticipantProducerTracks
                                                            {
                                                                      ParticipantId = remote.ParticipantId,
                                                                      AudioProducerId = remote.AudioProduceId ?? string.Empty,
                                                                      SecondaryAudioProducerId = remote.SecondaryAudioProduceId ?? string.Empty,
                                                                      VideoProducerId = remote.VideoProduceId ?? string.Empty
                                                            };

                                                            if (member is null)
                                                            {
                                                                      member = new ParticipantModel
                                                                      {
                                                                                ParticipantId = remote.ParticipantId,
                                                                                IsAudioEnabled = joinedParticipant?.Mic ?? !string.IsNullOrWhiteSpace(tracks.AudioProducerId),
                                                                                IsVideoEnabled = joinedParticipant is not null
                                                                                          ? joinedParticipant.Camera || joinedParticipant.Screen
                                                                                          : !string.IsNullOrWhiteSpace(tracks.VideoProducerId),
                                                                                Connected = false,
                                                                                Connecting = true,
                                                                                ProducerTracks = tracks
                                                                      };
                                                                      MeetingVM.Participants.Add(member);
                                                            }
                                                            else
                                                            {
                                                                      member.ProducerTracks = tracks;
                                                                      if (joinedParticipant is not null)
                                                                      {
                                                                                member.IsAudioEnabled = joinedParticipant.Mic;
                                                                                member.IsVideoEnabled = joinedParticipant.Camera || joinedParticipant.Screen;
                                                                      }
                                                            }

                                                            if (!string.IsNullOrWhiteSpace(tracks.AudioProducerId))
                                                            {
                                                                      AppLog.Log($"Requesting audio consumer for participant {remote.ParticipantId}");
                                                                      await InvokeCreateConsumer(remote.ParticipantId, rtpCapabilities!, tracks.AudioProducerId, "audio");
                                                            }
                                                            if (!string.IsNullOrWhiteSpace(tracks.SecondaryAudioProducerId))
                                                            {
                                                                      AppLog.Log($"Requesting secondary audio consumer for participant {remote.ParticipantId}");
                                                                      await InvokeCreateConsumer(remote.ParticipantId, rtpCapabilities!, tracks.SecondaryAudioProducerId, "audio");
                                                            }
                                                            if (!string.IsNullOrWhiteSpace(tracks.VideoProducerId))
                                                            {
                                                                      AppLog.Log($"Requesting video consumer for participant {remote.ParticipantId}");
                                                                      await InvokeCreateConsumer(remote.ParticipantId, rtpCapabilities!, tracks.VideoProducerId, "video");
                                                            }
                                                  }
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Initial consumer discovery failed: {exception.Message}");
                                        }
                                        finally
                                        {
                                                  // IsJoining is a UI/loading state, not a proxy for whether there are
                                                  // remote producers. Finish the join once initial discovery has been
                                                  // attempted; each consumer attaches and renders independently.
                                                  MeetingVM.IsJoining = false;
                                                  OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        }
                              });
                              
                              connection.On<ParticipantStreamToggleResponse>(ClientMethods.ReceiveMemberStreamToggle, response =>
                              {
                              });

                              connection.On<SendMessageResponse>(ClientMethods.ReceiveMessage, response =>
                              {
                                       
                                        AppLog.Log($"Received a new message from {response.SenderUserName} of id {response.SenderId} || ({response.SenderId==MeetingVM.Meeting.HostId} || {response.SenderId==MeetingVM.MeetingParticipant.Id} ) saying {response.Message} {MeetingVM!.MeetingSettings.MeetingChatMode}");
                  
                                        if (MeetingVM!.MeetingSettings.MeetingChatMode == StreamingSDK.Domain.Interfaces.MeetingChatMode.HOSTONLY) 
                                        {
                                                  if(response.SenderId!=MeetingVM.MeetingParticipant.Id &&  response.SenderId != MeetingVM.Meeting.HostId && MeetingVM.Meeting.HostId !=MeetingVM.MeetingParticipant.Id) 
                                                  {
                                                            AppLog.Log(" Returning in chat event");
                                                            return;
                                                  }
                                        }
                                        ChatMessages.Add(new ChatMessageEntity
                                        {
                                                  Id = response.Id,
                                                  ChatRoomId = response.ChatRoomId,
                                                  Message = response.Message,
                                                  SenderName = response.SenderUserName,
                                                  TimeStamp = response.TimeStamp,
                                                  SenderId = response.SenderId
                                        });
                                        if (MeetingVM!.IsChatActive==false) 
                                        {
                                                  MeetingVM.HasNewMessage = true;
                                        }
                                        OnChatMessage?.Invoke(this, new EventArgs());
                              });

                              connection.On<JoinMeetingResponse>(ClientMethods.ReceiveMeeting, async response =>
                              {
                                        AppLog.Log($"Meeting Received (GetMeeting) :  {JsonSerializer.Serialize(response)}");
                                        MeetingVM!.JoinedParticipants = response.Participants ?? new List<MeetingParticipantEntity>();
                                        var participant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        if (participant is null)
                                        {
                                                  _waitingRoomRejoinRegistration?.TrySetException(
                                                            new InvalidOperationException("The server did not return the current participant in the waiting-room response."));
                                                  AppLog.Log($"[MEETING] Waiting-room response omitted current participant {response.ParticipantId} for meeting {response.Meeting?.Id}.");
                                                  return;
                                        }

                                        MeetingVM.MeetingParticipant.Email = participant.Email;
                                        MeetingVM.MeetingParticipant.Id = participant.Id;
                                        MeetingVM.MeetingParticipant.UserName = participant.UserName;
                                        MeetingVM.MeetingParticipant.JoinTimeStamp = participant.JoinTimeStamp;
                                        MeetingVM.MeetingParticipant.UserId = participant.UserId;

                                        MeetingVM.Meeting = response.Meeting;
                                        MeetingVM.MeetingSettings = response.Settings;
                                        var hostId = response.Meeting.HostId;
                                        var currentUserIsHost =
                                                  string.Equals(response.ParticipantId, hostId, StringComparison.Ordinal) ||
                                                  string.Equals(participant?.UserId, hostId, StringComparison.Ordinal);
                                        var hostIsPresentInLobbySnapshot = response.Participants?.Any(x =>
                                                  string.Equals(x.Id, hostId, StringComparison.Ordinal) ||
                                                  string.Equals(x.UserId, hostId, StringComparison.Ordinal)) == true;
                                        MeetingVM.IsHostWaiting = response.Meeting.IsHostFirstProtocol &&
                                                  !currentUserIsHost && !hostIsPresentInLobbySnapshot;
                                        _waitingRoomRejoinRegistration?.TrySetResult(true);
                                  /*      if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(MeetingVM.Meeting.HostId) || MeetingVM.MeetingParticipant.Id==MeetingVM.Meeting.HostId)
                                        {
                                                  MeetingVM.IsHostWaiting = false;
                                        }
                                        else 
                                        {
                                                  if (MeetingVM.Meeting.IsHostFirstProtocol) 
                                                  {
                                                            MeetingVM.IsHostWaiting = true;
                                                  }
                                        }*/
                                                  //  (ViewModel.Meeting.IsHostFirstProtocol && ViewModel.JoinedParticipants.Any(x => x.Id == ViewModel.Meeting.HostId) == false && ViewModel.Meeting.HostId != ViewModel.MeetingParticipant.Id)
                                         OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              });

                              bool SessionLoading = false;
                             
                              connection.On<RecordingSessionTokenResponse>(ClientMethods.RecordSessionToken, async data =>
                              {
                                        RecordingSessionToken=data.Token;
                                        OnRecordingSessionToken?.Invoke(this, new RecordSessionTokenEventArgs { Token = data.Token });
                              });
                              connection.On<JoinMeetingResponse>(ClientMethods.JoinSuccess, async response =>
                              {
                                        if (SessionLoading == true) 
                                        {
                                                  return;
                                        }
                                        SessionLoading = true;
                                        AppLog.Log($"Meeting Joined (JoinMeeting): {JsonSerializer.Serialize(response)}");
                                        // Set current session state before any hub round-trip. In particular,
                                        // the waiting-lobby cleanup must use the participant ID from this join,
                                        // not a stale ID retained from a previous visit/reconnect.
                                        MeetingVM!.Meeting = response.Meeting;
                                        MeetingVM.JoinedParticipants = response.Participants ?? new List<MeetingParticipantEntity>();
                                        var participant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        if (participant is not null)
                                        {
                                                  MeetingVM.MeetingParticipant = participant;
                                        }

                                        // Waiting for the host must not skip router setup or remote-producer discovery.
                                        var hostId = response.Meeting.HostId;
                                        var currentUserIsHost =
                                                  string.Equals(response.ParticipantId, hostId, StringComparison.Ordinal) ||
                                                  string.Equals(participant?.UserId, hostId, StringComparison.Ordinal);
                                        var hostIsPresent = MeetingVM.JoinedParticipants.Any(x =>
                                                  string.Equals(x.Id, hostId, StringComparison.Ordinal) ||
                                                  string.Equals(x.UserId, hostId, StringComparison.Ordinal));
                                        var shouldWaitForHost = response.Meeting.IsHostFirstProtocol &&
                                                  !currentUserIsHost && !hostIsPresent;
                                        MeetingVM.IsHostWaiting = shouldWaitForHost;
                                        MeetingVM.IsWaitingRoom = false;
                                        MeetingVM.IsJoining = true;
                                        if (shouldWaitForHost)
                                        {
                                                  await InvokeHostWaitingLobby();
                                                  OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                        }
                                        //Set the meeting parameters
#if RELEASE
                                        MeetingVM.MeetingSettings.CloudRecordOnJoin = response.Settings.CloudRecordOnJoin;
#endif
                                        ChatMessages = response.ChatMessages;
                                        //MeetingVM.MeetingSettings = response.Settings;
                                        await ConnectChat();
                                       // AppLog.Log($"JSModule is null on join : {JSModule is null}");
                                        await CreateDeviceAsync();
                                   
                                        //Set the Participants
                                        MeetingVM.Participants.Clear();
                                        MeetingVM.Participants.AddRange(response.Participants.Select(x => new ParticipantModel { ParticipantId=x.Id,IsAudioEnabled = x.Mic, IsVideoEnabled = x.Camera, ProducerTracks = response.ProducerStreams.FirstOrDefault(part => part.ParticipantId == x.Id) }));
                                        //await  OpenMedia();
                                        OnUserJoined.Invoke(this, EventArgs.Empty);

                                        if (MeetingVM.JoinedParticipants.Any(x => x.Screen)) 
                                        {
                                                  var presenter = MeetingVM.JoinedParticipants.LastOrDefault(x => x.Screen);
                                                  OnMemberPresenting?.Invoke(this, new ParticipantPresentingArgs { ToggleAction = true, ParticipantId = presenter.Id });
                                        }
                                        SessionLoading = false;
                                        await InvokeGetRouterRtpCapabilites();
                              });

                              OnMemberProducerConnectionArgs += MeetingRoomService_OnMemberTrackConnected;
                    }
                    public async Task UnloadUserSession() 
                    {
                              AppLog.Log("Unloading user session.");
                              await CloseStreamsAndTracks();

                              await CloseAllProducers();
                              await CloseAllConsumers();
                              await CloseAllTransports();

                              MeetingVM.JoinedParticipants.Clear();
                              MeetingVM.Participants.Clear();
                              MeetingVM.IsHostWaiting = true;
                              if (MeetingVM.MeetingParticipant.Screen)
                              {
                                        await InvokeMemberPresenting(false);
                              }
                              await InvokeHostWaitingLobby();
                              OnHostLeft?.Invoke(this, EventArgs.Empty);
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              OnMeetingLoaded?.Invoke(this, new EventArgs());
                              AppLog.Log("Unloaded user session.");
                    }
                    private void MeetingRoomService_OnMemberTrackConnected(object? sender, MemberProducerConnectionArgs e)
                    {
                              var participant=MeetingVM!.Participants.FirstOrDefault(x => x.ParticipantId == e.ParticipantId);
          
                              if (participant is null)
                              {
                                        //  throw new Exception("Participant is null .....");
                                        return;
                              }
                              participant.Connecting = false;
                              participant.Connected = true;
                              
                              OnMeetingLoaded?.Invoke(this, new EventArgs());
                    }

                    public async Task RefreshMeetingPage() 
                    {
                              await JSModule!.InvokeVoidAsync("ReloadPage");
                    }
                    public async Task DisableCamera() 
                    {
                              MeetingVM!.MeetingParticipant.Camera = false;
                              await InvokeToggleMemberStream();
                    }
                    public async Task CloseCameraVideoTrack() 
                    {
                              if (CameraVideoTrack is not null)
                              {
                                        await CloseTrack(CameraVideoTrack);
                                        await CameraVideoTrack!.DisposeAsync();
                                        CameraVideoTrack = null;
                              }
                    }
                    public async Task CloseScreenVideoTrack()
                    {
                              if (ScreenVideoTrack is not null)
                              {
                                        await CloseTrack(ScreenVideoTrack);
                                        await ScreenVideoTrack.DisposeAsync();
                                        ScreenVideoTrack = null;
                              }
                    }
                    public async Task StopScreenShare()
                    {
                              MeetingVM!.MeetingParticipant.Screen = false;
                              ScreenVideoProducerAvailable = false;
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);

                              await InvokeMemberPresenting(false);
                              await JSModule!.InvokeVoidAsync("StopScreenShare");
                              await CloseScreenVideoTrack();

                              if (ScreenAudioTrack is not null)
                              {
                                        await CloseTrack(ScreenAudioTrack);
                                        await ScreenAudioTrack.DisposeAsync();
                                        ScreenAudioTrack = null;
                              }
                              if (ScreenStream is not null)
                              {
                                        await CloseScreenStream();
                                        await ScreenStream.DisposeAsync();
                                        ScreenStream = null;
                              }
                    }
                    public event EventHandler OnStreamWipe;

                    // Shared notification channel used by meeting child components. The
                    // NotificationComponent renders these through the existing toast UI.
                    public event EventHandler<UserNotificationEventArgs>? OnUserNotification;

                    public void NotifyUser(string title, string message, bool isAlert = false, string memberPrompt = "")
                    {
                              OnUserNotification?.Invoke(this, new UserNotificationEventArgs
                              {
                                        Title = title ?? string.Empty,
                                        Message = message ?? string.Empty,
                                        IsAlert = isAlert,
                                        MemberPrompt = memberPrompt ?? string.Empty
                              });
                    }
                    public async Task ReconnectMeetingSession() 
                    {
                              // await GetMeeting(string.Empty,MeetingVM.MeetingParticipant.Id);
                              //await JoinMeeting(string.Empty,MeetingVM.MeetingParticipant.Id);

                              if (MeetingVM!.IsWaitingRoom) 
                              {
                                        return;
                              }
                              OnStreamWipe?.Invoke(this, EventArgs.Empty);
                              MeetingVM!.MemberTracks.Clear();
                              await InvokeRestoreMeetingSession();
                              await InvokeToggleMemberStream();

                              SendTransportAvailable = false;
                              RecvTransportAvailable = false;
                              VideoProducerAvailable = false;
                              ScreenVideoProducerAvailable = false;
                              await CloseAllProducersForReconnect();
                              lock (ConsumerProducerRequestsLock)
                              {
                                        ConsumerProducerRequests.Clear();
                                        ConsumerProducerRetryCounts.Clear();
                              }

                              //return;
                              AppLog.Log(1);
                              await CloseAllConsumers();
                              AppLog.Log(2);
                              await CloseAllTransports();
                              AppLog.Log(3);
                              AppLog.Log(RouterRtpCapabilites);
                              await CreateDeviceAsync();
                              await LoadDeviceAsync(RouterRtpCapabilites);
                              AppLog.Log(4);
                              //AppLog.Log(connection.State);
                              AppLog.Log(CameraVideoTrack);
                              AppLog.Log(ScreenVideoTrack);
                              if (MeetingVM.MeetingParticipant.Screen)
                              {
                                        var screenTrackIsLive = ScreenStream is not null &&
                                                  await JSModule!.InvokeAsync<bool>("HasLiveVideoTrack", ScreenStream);
                                        if (!screenTrackIsLive)
                                        {
                                                  MeetingVM.MeetingParticipant.Screen = false;
                                                  await InvokeMemberPresenting(false);
                                                  await CloseScreenVideoTrack();
                                                  if (ScreenStream is not null)
                                                  {
                                                            await ScreenStream.DisposeAsync();
                                                            ScreenStream = null;
                                                  }
                                                  AppLog.Log("Screen share capture ended during reconnect and needs a new user share action.");
                                        }
                              }
                              AppLog.Log(5);
                              await InvokeRequestNewTransports();
                              AppLog.Log(7);
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              OnMediaSessionRestored?.Invoke(this, EventArgs.Empty);

                    }

                    public async Task<bool> SwapTracks(string mode = "")
                    {

                              IJSObjectReference? track = null;

                              if (mode == "screen")
                              {
                                        if (ScreenVideoTrack is null)
                                        {
                                                  await StartScreenShareAsync();
                                                  if (ScreenVideoTrack is null)
                                                  {
                                                            return false;
                                                  }
                                        }

                                        track = ScreenVideoTrack;
                              }
                              else if (mode == "camera") 
                              {
                                        if (CameraVideoTrack is null) 
                                        {
                                                  await OpenCamera();
                                        }
                                        track = CameraVideoTrack;
                                        if (ScreenVideoTrack is not null)
                                        {
                                                  await InvokeMemberPresenting(false);
                                                  await CloseScreenVideoTrack();
                                        }
                                       
                              }
                              if (track is null)
                              {
                                        return false;
                              }

                              try
                              {
                                        if (await HasVideoProducer())
                                        {
                                                  await SwapVideoProducerTrack(track);
                                        }
                                        else
                                        {
                                                  await ProduceVideoTrack(track);
                                        }
                              }
                              catch
                              {
                                        if (mode == "screen")
                                        {
                                                  await StopScreenShare();
                                        }

                                        throw;
                              }

                              if (mode == "screen")
                              {
                                        if (!ScreenVideoProducerAvailable)
                                        {
                                                  await StopScreenShare();
                                                  return false;
                                        }

                                        MeetingVM!.MeetingParticipant.Screen = true;
                                        MeetingVM.MeetingParticipant.Camera = false;
                                        await InvokeToggleMemberStream();
                                        await InvokeMemberPresenting(true);
                                        await CloseCameraVideoTrack();
                              }

                              return true;
                    }
                    public async Task ConnectChat() 
                    {
                              if (MeetingVM!.MeetingParticipant.Id == MeetingVM.Meeting.HostId) 
                              {
                                        await connection!.InvokeAsync("HostSubscribe", new HostSubscriptionRequest { HostId = MeetingVM.Meeting.HostId });
                              }
                             await connection!.InvokeAsync("ChatRoomSubscribe", 
                                       new ChatSubscrptionRequest 
                                       {
                                                 MeetingId=MeetingVM.Meeting.Id,
                                                 ChatRoomId=MeetingVM.Meeting.ChatRoomId,
                                                 UserId=MeetingVM.MeetingParticipant.UserId
                                       }
                                       );
                    }

                    public async Task ConnectionClosed(Exception e) 
                    {
                              AppLog.Log("ConnectionClosed function invoked since disconnected completely ");
                              OnDisconnected?.Invoke(this, EventArgs.Empty);
                    }
                    public async Task ConnectionReconnected(string e) 
                    {
                              AppLog.Log("Reconnected connection to server session");
                             
                              AppLog.Log("Executed ReconnectMeetingSession() after reconnect");
                              OnReconnected?.Invoke(this, EventArgs.Empty);
                              await ReconnectMeetingSession();
                    }
                    public async Task ConnectionReconnecting(Exception e)
                    {
                              AppLog.Log($"SignalR automatic reconnect started. State={connection?.State}; error={e?.Message}");
                              try
                              {
                                        if (JSModule is not null)
                                        {
                                                  await JSModule.InvokeVoidAsync("NotifySignalRReconnecting");
                                        }
                              }
                              catch (Exception notificationError)
                              {
                                        AppLog.Log($"Could not dispatch browser reconnect notification: {notificationError.Message}");
                              }
                              await NotifyMeetingDisconnect();
                              OnReconnecting?.Invoke(this, EventArgs.Empty);
                              OnStreamWipe?.Invoke(this, EventArgs.Empty);
                    }

                    public async Task RequestMediaRecvTransport() 
                    {

                              await connection!.InvokeAsync("CreateParticipantTransport", new  ParticipantTransportRequest
                                        {
                                        MeetingId=MeetingVM!.Meeting.Id,
                                        IsReceiver=true,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public async Task RequestMediaSendTransport()
                    {
                              await connection!.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest
                              {
                                        MeetingId = MeetingVM!.Meeting.Id,
                                        IsReceiver = false,
                                        ParticipantId = MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public HubConnectionState SignalrConnectionState { get => connection is not null ? connection.State : HubConnectionState.Disconnected; }
                    public async Task SendMessage(string message)
                    {
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        if(MeetingVM is null) 
                                        {
                                                  return;
                                        }
                                        await connection!.InvokeAsync(ServerHubMethods.SendMeetingMessage,
                                                  new SendMessageRequest {ChatRoomId=MeetingVM.Meeting.ChatRoomId,
                                                            Message= message,
                                                            MeetingId=MeetingVM.Meeting.Id,
                                                            SenderId=MeetingVM.MeetingParticipant.Id,
                                                            SenderUserName=MeetingVM.MeetingParticipant.UserName,
                                                            Timestamp=DateTimeOffset.UtcNow
                                                 
                                                  });
                              } 
                    }

                    public async Task SendMessageToHost(MessageHostRequest request) 
                    {
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        if (MeetingVM is null)
                                        {
                                                  return;
                                        }
                                        await connection!.InvokeAsync(ServerHubMethods.MessageHost, request);
                              }
                    }
                    public async Task SendMessageRequest(SendMessageRequest request) 
                    {
                            
                              await connection!.InvokeAsync(ServerHubMethods.SendMeetingMessage, request);
                    }

                    public async Task GetMeeting(string username, string userid)
                    {

                              AppLog.Log($" Getting meeting ....connection state :{connection.State}");

                              /* while (connection?.State != HubConnectionState.Connected)
                               { }*/
                     
                              await connection!.InvokeAsync("GetMeetingConference", new GetMeetingRequest
                              {
                                        MemberSettings = new ParticipantSettings
                                        {
                                                  //VideoEnabled= , 
                                                  //AudioEnabled=
                                                  VideoEnabled = MeetingVM!.MeetingParticipant.Camera,
                                                  AudioEnabled = MeetingVM!.MeetingParticipant.Mic
                                        },
                                        MeetingId = MeetingVM.Meeting.Id,
                                        UserId = userid,
                                        UserName = username
                              });

                    }
                    public async Task JoinMeeting(string username, string userid)
                    {
                              var isRejoiningAfterExplicitLeave =
                                        string.Equals(ExplicitlyLeftMeetingId, MeetingVM?.Meeting.Id, StringComparison.Ordinal);

                              // LeaveMeeting removes the server participant and does not recreate it
                              // merely to display the terminal waiting room. Re-register only after
                              // the user explicitly selects Join, and wait for ReceiveMeeting before
                              // asking the hub to admit that participant.
                              if (isRejoiningAfterExplicitLeave)
                              {
                                        var registrationReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                                        _waitingRoomRejoinRegistration = registrationReady;
                                        try
                                        {
                                                  await GetMeeting(username, userid);
                                                  await registrationReady.Task.WaitAsync(TimeSpan.FromSeconds(15));
                                        }
                                        finally
                                        {
                                                  _waitingRoomRejoinRegistration = null;
                                        }
                              }

                              AppLog.Log($" Joining meeting ......conn state :{connection!.State}");
                              await connection!.InvokeAsync("JoinConferenceMeeting", new JoinMeetingRequest
                                        {
                                                  MemberSettings = new ParticipantSettings
                                                  {
                                                            VideoEnabled = MeetingVM!.MeetingParticipant.Camera,
                                                            AudioEnabled = MeetingVM!.MeetingParticipant.Mic
                                                  },
                                                  MeetingId = MeetingVM.Meeting.Id,
                                                  UserId = userid,
                                                  UserName = username
                                        });
                              ExplicitlyLeftMeetingId = string.Empty;
                    }
                    public async Task LeaveMeeting() 
                    {
                              // This is a user-initiated exit, not a temporary network reconnect.
                              // Suppress waiting-room server registration until JoinMeeting is selected.
                              ExplicitlyLeftMeetingId = MeetingVM?.Meeting.Id ?? string.Empty;
                              //IsLeavingMeeting = true;
                              
                              if (MeetingVM!.IsRecording) 
                              {
                                        return;
                              }
                              if (connection is null) return;
                              if(connection.State != HubConnectionState.Connected) 
                              {
                                        return;

                              }
                              await InvokeLeaveMeeting();
                              await CloseStreamsAndTracks();


                              await ClearProducersAndConsumers();
                              await CloseAllTransports();
                              MeetingVM!.IsJoining = false;
                              MeetingVM!.IsHostWaiting = false;
                              await ClearMeetingProperties(preserveWaitingRoomIdentity: true);
                              // Do not call GetMeetingConference here. That hub method registers a
                              // new waiting-room participant session, which makes an intentional
                              // meeting exit look like a reconnect to the server. ClearMeetingProperties
                              // preserves the meeting details and local identity needed to render the
                              // waiting room; the server will register the participant only if Join is
                              // explicitly selected again.
      
                              RouterRtpCapabilites = string.Empty;
                              SendTransportAvailable = false;
                              RecvTransportAvailable = false;
                              
                              MeetingVM!.IsWaitingRoom = true;
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              if (FallBackUrl is not null && FallBackUrl != string.Empty) 
                              {
                                        await Redirect();
                              }
                              IsLeavingMeeting = false;


                    }

                    public async Task Redirect() 
                    {
                              await JSModule!.InvokeVoidAsync("RedirectToUrl", FallBackUrl);
                    }
                    public async Task ClearProducersAndConsumers() 
                    {
                              await CloseVideoProducers();
                              await CloseAudioProducers();

                              await CloseAllConsumers();
                    }
                    string UserName { get; set; } = string.Empty;
                    string UserId { get; set; } = string.Empty;

                    public async Task ClearMeetingProperties(bool preserveWaitingRoomIdentity = false)
                    {
                              if (MeetingVM is null)
                              {
                                        return;
                              }
                              MeetingVM.Participants.Clear();
                              MeetingVM.JoinedParticipants.Clear();
                              MeetingVM.MemberTracks.Clear();
                              var previousParticipant = MeetingVM.MeetingParticipant;
                              UserName = previousParticipant.UserName;
                              UserId = previousParticipant.UserId;
                              if (preserveWaitingRoomIdentity)
                              {
                                        // Keep the current meeting metadata and participant identity
                                        // locally. Rendering the waiting room must not register a new
                                        // server-side participant session after an explicit Leave.
                                        MeetingVM.MeetingParticipant = new MeetingParticipantEntity
                                        {
                                                  Id = previousParticipant.Id,
                                                  UserId = previousParticipant.UserId,
                                                  UserName = previousParticipant.UserName,
                                                  Email = previousParticipant.Email,
                                                  MeetingId = MeetingVM.Meeting.Id,
                                                  Mic = previousParticipant.Mic,
                                                  Camera = previousParticipant.Camera,
                                                  Screen = false
                                        };
                              }
                              else
                              {
                                        // Retain the existing reset semantics for host-leave handling.
                                        MeetingVM.MeetingParticipant = new MeetingParticipantEntity();
                                        MeetingVM.Meeting = new MeetingEntity
                                        {
                                                  Id = MeetingVM.Meeting.Id,
                                                  Title = MeetingVM.Meeting.Title
                                        };
                              }
                              MeetingVM.IsJoining = false;
                              MeetingVM.IsWaitingRoom = true;
                    }

                    public async Task ToWaitingRoom() 
                    {
                              MeetingVM!.IsJoining = true;
                    }

                    public async Task CloseStreamsAndTracks() 
                    {
                              var participantTracks = MeetingVM.MemberTracks.Where(x => x.ParticipantId == MeetingVM.MeetingParticipant.Id).ToList();
                              if (CameraVideoTrack is not null)
                              {
                                        await CloseTrack(CameraVideoTrack);
                                        await CameraVideoTrack.DisposeAsync();
                                        CameraVideoTrack = null;
                                        
                              }
                              if (MicAudioTrack is not null)
                              {
                                        await CloseTrack(MicAudioTrack);
                                        await MicAudioTrack.DisposeAsync();
                                        MicAudioTrack = null;
                              }
                              if (ScreenVideoTrack is not null)
                              {
                                        await CloseTrack(ScreenVideoTrack);
                                        await ScreenVideoTrack.DisposeAsync();
                                        ScreenVideoTrack = null;
                              }
                              
                              if (ScreenAudioTrack is not null)
                              {
                                        await CloseTrack(ScreenAudioTrack);
                                        await ScreenAudioTrack.DisposeAsync();
                                        ScreenAudioTrack = null;
                              }
                              if (CameraStream is not null)
                              {
                                        await CloseCameraStream();
                                        await CameraStream.DisposeAsync();
                                        CameraStream = null;
                              }
                              if(ScreenStream is not null) 
                              {
                                        await CloseScreenStream();
                                        await ScreenStream.DisposeAsync();
                                        ScreenStream = null;
                              }
                              foreach(var track in participantTracks) 
                              {
                                        MeetingVM.MemberTracks.Remove(track);
                              }
                    }

                    public async Task JSCleanMeetingObjects()
                    {
                              await JSModule.InvokeVoidAsync("LeaveMeetingCleanup");
                    }
                    public async Task<bool> OpenScreen()
                    {
                              await StartScreenShareAsync();
                              if (ScreenStream is null)
                              {
                                        return false;
                              }
                              OnScreenStreamReady.Invoke(this, new ParticipantStreamArgs {Stream=ScreenStream });
                              return true;
                    }
                    
                    public async Task OpenMedia(bool offset = true) 
                    {
                              await GetUserMediaAsync(MeetingVM.AudioDeviceId, MeetingVM.VideoDeviceId, offset: offset);
                              if (CameraStream is not null)
                              {
                                        OnUserStreamReady?.Invoke(this, new ParticipantStreamArgs { Stream = CameraStream });
                              }
                    }

                    public async Task ToggleWaitingRoomAudio() 
                    {
                              if (CameraStream is not null)
                              {
                                        MeetingVM.MeetingParticipant.Mic = !MeetingVM.MeetingParticipant.Mic;
                                        await JSModule.InvokeVoidAsync("ToggleStreamAudio", CameraStream);
                              }

                    }
                    public async Task ToggleWaitingRoomVideo() 
                    {
                              if (CameraStream is not null)
                              {
                                        MeetingVM.MeetingParticipant.Camera = !MeetingVM.MeetingParticipant.Camera;

                                        await JSModule.InvokeVoidAsync("ToggleStreamVideo", CameraStream);
                              }
                    }

                    public async Task ShowWaitingRoomStream() 
                    {
                              AppLog.Log("Showing CameraStream");
                              if (CameraStream is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("ShowWaitingRoomStream",CameraStream);
                              }
                    }
                    public async Task StreamUserMedia() 
                    {
                              if (MeetingVM!.MeetingParticipant.Camera && CameraVideoTrack is not null)
                              {
                                        AppLog.Log("StreamUserMedia()");
                                        await ProduceVideoTrack(CameraVideoTrack);
                              }
                              if (MeetingVM.MeetingParticipant.Mic && MicAudioTrack is not null)
                              {
                                        AppLog.Log("Producing microphone audio...");
                                        await ProduceAudioTrack(MicAudioTrack);
                              }
                    }
                    public async Task StreamScreenMedia()
                    {
                              AppLog.Log("StreamScreenMedia()");
                              if (MeetingVM!.MeetingParticipant.Screen &&
                                        ScreenStream is not null &&
                                        await JSModule!.InvokeAsync<bool>("HasLiveVideoTrack", ScreenStream))
                              {
                                        if (ScreenVideoTrack is not null)
                                        {
                                                  await ProduceVideoTrack(ScreenVideoTrack);
                                        }
                                        await ProduceAudioAsync(ScreenStream);
                              }
                    }

                    public async Task StopStreamingMedia() 
                    {
                              await CloseVideoProducers();
                    }
                    public async Task StopStreamingScreen() 
                    {
                    }

                    public async Task ShareScreen() 
                    {
                              if (CameraStream is not null)
                              {
                                        if (ScreenStream is not null)
                                        {
                                                  await SwapVideoProducer(ScreenStream);
                                        }
                              }
                    }
                    public async Task ShareUserMedia() 
                    {
                              await OpenMedia();
                              await StreamScreenMedia();
                    }
                    public async Task StartRecording() 
                    {

                    }

         
                    public string FallBackUrl { get; set; }
            
          }

}
