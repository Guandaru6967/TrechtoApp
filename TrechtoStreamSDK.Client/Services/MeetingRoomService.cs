using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using Sentry.Protocol;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Application.Service;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.IService;
using Supabase.Gotrue;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using TrechtoStreamSDK.Client.ViewModels;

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
                              Console.WriteLine(hubUrl);
                              connection = new HubConnectionBuilder().WithUrl(hubUrl, options =>
                              {
                                        options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;

                                        //var appViewModel = Application.Current.BindingContext as ApplicationViewModel;
                                        //AppLog.Log($"AuthToken : , {AuthJwtToken}");

                                        //options.AccessTokenProvider = () => Task.FromResult(authToken);
                              }).WithAutomaticReconnect().Build();
                              //WithAutomaticReconnect(Enumerable.Range(0,15).Select(x=>TimeSpan.FromMilliseconds((1+x)*750 )).ToArray()).Build();
                              //connection.KeepAliveInterval = TimeSpan.FromSeconds(10);
                              // connection.ServerTimeout = TimeSpan.FromSeconds(10);
                              SetupHandlers();
                              connection.Closed += ConnectionClosed;
                              connection.Reconnecting += ConnectionReconnecting;
                              connection.Reconnected += ConnectionReconnected;
                             
                              await connection.StartAsync();
                              Console.WriteLine(connection.State);
                    }

                    string RouterRtpCapabilites = string.Empty;
                    bool IsDeviceLoaded { get; set; } = false;

                    bool SendTransportAvailable { get; set; } = false;
                    bool RecvTransportAvailable { get; set; } = false;

                    bool VideoProducerAvailable { get; set; } = false;
             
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
                    public void SetupHandlers() 
                    {
                              connection.On<ClientConsumerRtpResponse>(ClientMethods.ReceiveConsumerParameters, async response => 
                              {
                                        Console.WriteLine($"Received consumer params {JsonSerializer.Serialize(response)}");
                                        try
                                        {
                                                  await CreateConsumerAsync(response.ParticipantId, response.Kind, response.ConsumerId, response.ProducerId, response.RtpParameters);
                                        }
                                        catch(Exception error) 
                                        {
                                                  Console.WriteLine($"Error executing function {error.Message}");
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
                              connection.On<ProducerAvailableResponse>(ClientMethods.ReceiveProducerAvailable, async response =>
                              {
                                        Console.WriteLine($"Producer available received {response.ParticipantId}");
                                        if (MeetingVM!.IsHostWaiting) 
                                        {
                                                  return;

                                        }
                                        //if(response.ParticipantId==MeetingVM)
                                        if (RecvTransportAvailable) 
                                        {
                                                  var rtpCapabilities = await GetRtpCapabilites();
                                                  await InvokeCreateConsumer(response.ParticipantId,rtpCapabilities, response.ProducerId, response.Kind);
                                        }

                              });
                              connection.On<MemberStreamToggleResponse>(ClientMethods.ReceiveMemberTrackToggle, response => 
                              {
                                        var participant = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == response.ParticipantId);
                                        Console.WriteLine($"participant is null @ReceiveMemberTrackToggle {participant is null} {JsonSerializer.Serialize(response)}");
                                        if(participant is not null) 
                                        {
                                                  participant.IsAudioEnabled=response.Audio;
                                                  participant.IsVideoEnabled = response.Video;
                                                  var meetingparticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                                  meetingparticipant!.Camera = participant.IsVideoEnabled;
                                                  meetingparticipant!.Mic = participant.IsAudioEnabled;
                                                  Console.WriteLine($"Toggling participant streams.... {JsonSerializer.Serialize(participant)}");
                                                  OnMemberStreamToggle?.Invoke(this, new EventArgs());
                                        }
                              });
                              connection.On<MemberJoinedResponse>(ClientMethods.ReceiveMemberJoined, async response =>
                              {
                                        Console.WriteLine($"Member Joined {JsonSerializer.Serialize(response)} {JsonSerializer.Serialize(MeetingVM.Meeting)}");

                                        if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(response.Participant.Id) == false)
                                        {
                                                  MeetingVM.JoinedParticipants.Add(response.Participant);
                                        }

                                        var member = response.Participant;

                                        if (MeetingVM.Participants.Where(x => x.ParticipantId == member.Id).Any()==false)
                                        {
                                                  MeetingVM.Participants.Add(new ParticipantModel { ParticipantId = member.Id, IsAudioEnabled = member.Mic, IsVideoEnabled = member.Camera, ProducerTracks = new ParticipantProducerTracks() { ParticipantId = member.Id } });
                                        }

                                        /*
                                        * Invoke OnHostJoined
                                        */
                                        if (response.Participant.Id == MeetingVM.Meeting.HostId && MeetingVM.IsJoining==false )//MeetingVM.IsHostWaiting)
                                        {
                                                  Console.WriteLine("Host has hoined the meeting.");

                                                  MeetingVM.IsHostWaiting = false;

                                                  await GetMeeting(string.Empty, MeetingVM.MeetingParticipant.Id);
                                                  
                                                  await JoinMeeting(string.Empty , MeetingVM.MeetingParticipant.Id);

                                                  if (MeetingVM.MeetingParticipant.Mic|| MeetingVM.MeetingParticipant.Camera) 
                                                  {
                                                            await OpenMedia();

                                                            if (MeetingVM.MeetingParticipant.Camera == false) 
                                                            {
                                                                       await JSModule!.InvokeVoidAsync("ToggleStreamVideo", CameraStream);
                                                            }
                                                            if (MeetingVM.MeetingParticipant.Mic == false) 
                                                            {
                                                                      await JSModule!.InvokeVoidAsync("ToggleStreamAudio", CameraStream);
                                                            }

                                                  }

                                                  RouterRtpCapabilites = string.Empty;
                                                  SendTransportAvailable = false;
                                                  RecvTransportAvailable = false;

                                                  //await connection!.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest { MeetingId = MeetingVM.Meeting.Id, RtpCapabilities = string.Empty });
                                                  OnHostJoined?.Invoke(this , EventArgs.Empty);
                                                  OnMeetingLoaded?.Invoke(this , EventArgs.Empty);
                                                  MeetingVM.JoinedParticipants.Clear();
                                                  MeetingVM.Participants.Clear();
                                                  ClearOtherParticipantTracks();
                                        }

                                        /*
                                        Create consumer for Audio and VIdeo
                                         */
                                        if (response.Participant.Camera) 
                                        {
                                                  
                                        }

                                        OnMemberJoined?.Invoke(this, new ParticipantJoinedArgs { ParticipantId=response.Participant.Id,ParticipantUserName=response.Participant.UserName});
                                        
                              });
                              
                              connection.On<MemberLeftResponse>(ClientMethods.ReceiveParticipantLeft, async response =>
                              {
                                        string username = string.Empty;
                                        if (MeetingVM!.IsHostWaiting|| MeetingVM.MeetingParticipant.Id == response.ParticipantId) 
                                        {

                                                  return;
                                        }
                                      
                                        if (MeetingVM.Meeting.IsHostFirstProtocol) 
                                        {
                                                  Console.WriteLine($"Is host left : {MeetingVM.Meeting.HostId == response.ParticipantId} {response.ParticipantId} {MeetingVM.Meeting.HostId}");
                                                  if (MeetingVM.Meeting.HostId == response.ParticipantId)
                                                  {

                                                            await CloseAllProducers();
                                                            await CloseAllConsumers();

                                                            MeetingVM.JoinedParticipants.Clear();
                                                            MeetingVM.Participants.Clear();
                                                            MeetingVM.IsHostWaiting = true;
                                                            if (MeetingVM.MeetingParticipant.Screen) 
                                                            {
                                                                      await InvokeMemberPresenting(false);
                                                            }
                                                            await InvokeHostWaitingLobby();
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
                                                            foreach(var track in tracks) 
                                                            {
                                                                      if (track.TrackJSObject is not null)
                                                                      {
                                                                                await     track.TrackJSObject.DisposeAsync();
                                                                      }
                                                                      MeetingVM.MemberTracks.Remove(track);
                                                            }
                                                 
                                                  }
                                        }
                                        if (response.ParticipantId == MeetingVM.Meeting.HostId)
                                        {
                                                  OnHostLeft?.Invoke(this, EventArgs.Empty);
                                        }
                                        OnMemberLeft?.Invoke(this, new ParticipantLeftArgs() { ParticipantId=response.ParticipantId,ParticipantUserName=username,Reason=response.Reason});
                              });
                              
                              connection.On<RouterRtpCapabilitiesResponse>(ClientMethods.ReceiveRouterRtpCapabilities, async response =>
                              {
                                        Console.WriteLine("Received Router rtp capabilities");
                                        Console.WriteLine($"JSModule is null : {JSModule is null} {RouterRtpCapabilites == string.Empty} {JSModule}");

                                        if (RouterRtpCapabilites == string.Empty)
                                        {
                                                  RouterRtpCapabilites = response.RouterRtpCapabilities;
                                                  Console.WriteLine(111);
                                                  await LoadDeviceAsync(response.RouterRtpCapabilities);
                                                  IsDeviceLoaded = true;
                                                  Console.WriteLine(222);
                                                  //Create send and recv transports
                                                  await InvokeCreateRecvTransport();
                                                  Console.WriteLine(333);
                                                  await InvokeCreateSendTransport();

                                        }
                                       
                              });

                              connection.On<MemberProduceSuccess>(ClientMethods.ProducerSuccess, async response => 
                              {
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

                              connection.On<ClientTransportParamsResponse>(ClientMethods.TransportParameters, async response =>
                              {
                                        Console.WriteLine($"Received Transport params in Client : {JsonSerializer.Serialize(response)}");
                                       await  ProcessTransportParamsAsync(response.IsReceiver,response.Params.TransportParameters);
                                        /*    if (SendTransportAvailable) 
                                            {
                                                      await StreamUserMedia();
                                                      Console.WriteLine("Streaming user media....");
                                                     // await StreamScreenMedia();
                                            }
                                            if (RecvTransportAvailable) 
                                            {
                                                      await InvokeGetParticipantProducers();
                                                      Console.WriteLine("Streaming screen media....");
                                            }*/
                                        
                              });

                              connection.On<MemberScreenPresentResponse>(ClientMethods.ReceiveMemberPresent, response => 
                              {
                                        var participant = MeetingVM!.JoinedParticipants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        participant.Screen = response.Action;
                                   
                                        //participant.Camera = false;
                                        OnMemberPresenting?.Invoke(this, new ParticipantPresentingArgs() { ToggleAction=response.Action,ParticipantId=response.ParticipantId});
                              });

                              connection.On<MembersStreamProducersResponse>( ClientMethods.ReceiveMeetingProducers,async response => 
                              {
                                        Console.WriteLine($"Users producing stracks are  : {JsonSerializer.Serialize(response)}");
                                        Console.WriteLine($"MeetingVM.Participants  : {JsonSerializer.Serialize(MeetingVM.Participants)}");
                                        Console.WriteLine($"MeetingVM.JoinedParticipants  : {JsonSerializer.Serialize(MeetingVM.JoinedParticipants)}");
                                        //Console.WriteLine($"Users producing stracks are  : {JsonSerializer.Serialize(response)}");
                                     
                                        MeetingVM.IsJoining = !(response.ParticipantProducers.Where(x => x.ParticipantId != MeetingVM.MeetingParticipant.Id).Count() == 0);
                                        if (MeetingVM.IsJoining==false)
                                        {
                                                  OnMeetingLoaded?.Invoke(this,new EventArgs { });
                                                  return;
                                        }
                                        var rtpCapabilities = await GetRtpCapabilites();
                                     
                                        foreach (var participant in response.ParticipantProducers.Where(x=>x.ParticipantId!=MeetingVM.MeetingParticipant.Id)) 
                                        {
                                                  var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == participant.ParticipantId);
                                                  member?.ProducerTracks = new ParticipantProducerTracks
                                                  {
                                                            ParticipantId = participant.ParticipantId,
                                                            AudioProducerId = participant.AudioProduceId,
                                                            SecondaryAudioProducerId = participant.SecondaryAudioProduceId,
                                                            VideoProducerId = participant.VideoProduceId,
                                                  };
                                                  
                                                  if (participant.AudioProduceId != string.Empty)
                                                  {
                                                            Console.WriteLine($"Requesting audio consumer for participant {participant.ParticipantId}");
                                                            await InvokeCreateConsumer(participant.ParticipantId,rtpCapabilities, participant.AudioProduceId,"audio");
                                                  }
                                                  if (participant.SecondaryAudioProduceId != string.Empty)
                                                  {
                                                            Console.WriteLine($"Requesting secondary audio consumer for participant {participant.ParticipantId}");
                                                            await InvokeCreateConsumer(participant.ParticipantId,rtpCapabilities, participant.SecondaryAudioProduceId,"audio");
                                                  }
                                                  if (participant.VideoProduceId != string.Empty) 
                                                  {
                                                            Console.WriteLine($"Requesting video consumer for participant {participant.ParticipantId}");
                                                            await InvokeCreateConsumer(participant.ParticipantId, rtpCapabilities , participant.VideoProduceId,"video");
                                                  }

                                        }
                                        
                                        MeetingVM.IsJoining = ! (response.ParticipantProducers.Where(x => x.ParticipantId != MeetingVM.MeetingParticipant.Id)
                                        .All(x => x.AudioProduceId == string.Empty  
                                        && x.VideoProduceId == string.Empty 
                                        && x.SecondaryAudioProduceId == string.Empty));

                                        if (MeetingVM.IsJoining == false)
                                        {
                                                  OnMeetingLoaded?.Invoke(this, new EventArgs { });
                                        }

                              });
                              
                              connection.On<ParticipantStreamToggleResponse>(ClientMethods.ReceiveMemberStreamToggle, response =>
                              {
                              });

                              connection.On<SendMessageResponse>(ClientMethods.ReceiveMessage, response =>
                              {
                                       
                                        Console.WriteLine($"Received a new message from {response.SenderUserName} of id {response.SenderId} || ({response.SenderId==MeetingVM.Meeting.HostId} || {response.SenderId==MeetingVM.MeetingParticipant.Id} ) saying {response.Message} {MeetingVM!.MeetingSettings.MeetingChatMode}");
                  
                                        if (MeetingVM!.MeetingSettings.MeetingChatMode == StreamingSDK.Domain.Interfaces.MeetingChatMode.HOSTONLY) 
                                        {
                                                  if(response.SenderId!=MeetingVM.MeetingParticipant.Id &&  response.SenderId != MeetingVM.Meeting.HostId && MeetingVM.Meeting.HostId !=MeetingVM.MeetingParticipant.Id) 
                                                  {
                                                            Console.WriteLine(" Returning in chat event");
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
                                        Console.WriteLine($"Meeting Received:  {JsonSerializer.Serialize(response)}");
                                        MeetingVM!.JoinedParticipants = response.Participants;
                                        var participant = response.Participants.FirstOrDefault(x => x.Id == response.ParticipantId);

                                        MeetingVM.MeetingParticipant.Email = participant.Email;
                                        MeetingVM.MeetingParticipant.Id = participant.Id;
                                        MeetingVM.MeetingParticipant.UserName = participant.UserName;
                                        MeetingVM.MeetingParticipant.JoinTimeStamp = participant.JoinTimeStamp;
                                        MeetingVM.MeetingParticipant.UserId = participant.UserId;

                                        MeetingVM.Meeting = response.Meeting;
                                        MeetingVM.MeetingSettings = response.Settings;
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
                                         OnMeetingLoaded.Invoke(this, EventArgs.Empty);
                              });
                              
                              connection.On<JoinMeetingResponse>(ClientMethods.JoinSuccess, async response =>
                              {
                                        Console.WriteLine($"Meeting Joined: {JsonSerializer.Serialize(response)}");
                                        if (MeetingVM!.Meeting.IsHostFirstProtocol)
                                        {
                                                  if (response.Participants.Select(x => x.Id).Contains(MeetingVM.Meeting.HostId) || MeetingVM.MeetingParticipant.Id == MeetingVM.Meeting.HostId)
                                                  {
                                                            MeetingVM.IsJoining = true;
                                                            MeetingVM.IsHostWaiting = false;
                                                            await connection!.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest { MeetingId = MeetingVM.Meeting.Id, RtpCapabilities = string.Empty });
                                                             
                                                  }
                                                  else
                                                  {
                                                            if (MeetingVM.Meeting.IsHostFirstProtocol)
                                                            {
                                                                      MeetingVM.IsJoining = false;
                                                                      MeetingVM.IsHostWaiting = true;
                                                                      await InvokeHostWaitingLobby();
                                                                      OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                                                                      return;
                                                            }

                                                  }
                                        }
                                        else
                                        {
                                                  await connection!.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest { MeetingId = MeetingVM.Meeting.Id, RtpCapabilities = string.Empty });
                                        }
                                        //Set the meeting parameters
                                        MeetingVM.JoinedParticipants = response.Participants;
                                        var participant = response.Participants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        if (participant is not null)
                                        {
                                                  MeetingVM.MeetingParticipant = participant;
                                        }
                                        MeetingVM.Meeting = response.Meeting;
#if RELEASE
                                        MeetingVM.MeetingSettings.CloudRecordOnJoin = response.Settings.CloudRecordOnJoin;
#endif
                                        ChatMessages = response.ChatMessages;
                                        //MeetingVM.MeetingSettings = response.Settings;
                                        await ConnectChat();
                                       // Console.WriteLine($"JSModule is null on join : {JSModule is null}");
                                        await CreateDeviceAsync();
                                   
                                        //Set the Participants
                                        MeetingVM.Participants.Clear();
                                        MeetingVM.Participants.AddRange(response.Participants.Select(x => new ParticipantModel { ParticipantId=x.Id,IsAudioEnabled = x.Mic, IsVideoEnabled = x.Camera, ProducerTracks = response.ProducerStreams.FirstOrDefault(part => part.ParticipantId == x.Id) }));
                                        //await  OpenMedia();
                                        OnUserJoined.Invoke(this, EventArgs.Empty);

                                        if (MeetingVM.JoinedParticipants.Any(x => x.Screen)) 
                                        {
                                                  var presenter = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Screen);
                                                  OnMemberPresenting?.Invoke(this, new ParticipantPresentingArgs { ToggleAction = true, ParticipantId = presenter.Id });
                                        }
                              });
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
                    public async Task ReconnectMeetingSession() 
                    {
                              // await GetMeeting(string.Empty,MeetingVM.MeetingParticipant.Id);
                              //await JoinMeeting(string.Empty,MeetingVM.MeetingParticipant.Id);
                              await CloseStreamsAndTracks();
                              MeetingVM!.MemberTracks.Clear();
                              Console.WriteLine($"Reconnect camera 1 : {CameraVideoTrack}");
                              Console.WriteLine($"Reconnect screen 1 : {ScreenVideoTrack}");
                              if (MeetingVM.MeetingParticipant.Camera || MeetingVM.MeetingParticipant.Mic) 
                              {
                                        Console.WriteLine("Opening Media");
                                        await OpenMedia();
                                        if (MeetingVM.MeetingParticipant.Camera == false) 
                                        {
                                                  await JSModule!.InvokeVoidAsync("ToggleStreamVideo", CameraStream);
                                        }
                                        if (MeetingVM.MeetingParticipant.Mic == false)
                                        {
                                                  await JSModule.InvokeVoidAsync("ToggleStreamAudio", CameraStream);
                                        }
                              }
                              if (MeetingVM.MeetingParticipant.Screen)
                              {
                                        Console.WriteLine("Opening screen");
                                        await OpenScreen();
                              }
                              Console.WriteLine($"Reconnect camera : {CameraVideoTrack}");
                              Console.WriteLine($"Reconnect screen : {ScreenVideoTrack}");
                              await InvokeRestoreMeetingSession();
                              await CloseAllProducers();

                              SendTransportAvailable = false;
                              RecvTransportAvailable = false;
                              VideoProducerAvailable = false;

                              //return;
                              Console.WriteLine(1);
                              await CloseAllConsumers();
                              Console.WriteLine(2);
                              await CloseAllTransports();
                              Console.WriteLine(3);
                              Console.WriteLine(RouterRtpCapabilites);
                              await CreateDeviceAsync();
                              await LoadDeviceAsync(RouterRtpCapabilites);
                              Console.WriteLine(4);
                              //Console.WriteLine(connection.State);
                              Console.WriteLine(CameraVideoTrack);
                              Console.WriteLine(ScreenVideoTrack);
                           
                         
                              Console.WriteLine(5);
                              await InvokeCreateSendTransport();
                              Console.WriteLine(6);
                              await InvokeCreateRecvTransport();
                              Console.WriteLine(7);

                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);


                    }
                    public async Task SwapTracks(string mode = "")
                    {

                              IJSObjectReference track = null;
                              if (mode=="screen")
                              {
                                        //await CloseCameraVideoTrack();
                                        MeetingVM!.MeetingParticipant.Screen = true;
                                        await  CloseCameraVideoTrack();
                                        if (ScreenVideoTrack is null)
                                        {
                                                  await GetScreenShareMediaAsync();
                                                  if (ScreenVideoTrack is null)
                                                  {
                                                            return;
                                                  }
                                        }
                                        
                                        track = ScreenVideoTrack;
                                        await InvokeMemberPresenting(true);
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
                                        if (await HasVideoProducer())
                                        {
                                                  await SwapVideoProducerTrack(track);
                                        }
                                        else
                                        {
                                                  await ProduceVideoTrack(track);
                                        } 
                    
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

                              OnDisconnected?.Invoke(this, EventArgs.Empty);
                    }
                    public async Task ConnectionReconnected(string e) 
                    {
                              Console.WriteLine("Reconnected connection to signalr");
                             
                              Console.WriteLine("Executed ReconnectMeetingSession() after reconnect");
                              OnReconnected?.Invoke(this, EventArgs.Empty);
                              await ReconnectMeetingSession();
                    }
                    public async Task ConnectionReconnecting(Exception e) 
                    {
                              OnReconnecting?.Invoke(this, EventArgs.Empty);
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

                              Console.WriteLine($" Connection state :{connection.State}");

                              /* while (connection?.State != HubConnectionState.Connected)
                               { }*/
                     
                              await connection!.InvokeAsync("GetMeetingConference", new GetMeetingRequest
                              {
                                        MemberSettings = new ParticipantSettings
                                        {
                                                  //VideoEnabled= , 
                                                  //AudioEnabled=
                                                  VideoEnabled = MeetingVM.MeetingParticipant.Camera,
                                                  AudioEnabled = MeetingVM.MeetingParticipant.Mic
                                        },
                                        MeetingId = MeetingVM.Meeting.Id,
                                        UserId = userid,
                                        UserName = username
                              });

                    }
                    public async Task JoinMeeting(string username, string userid)
                    {
                             
                              Console.WriteLine($" Connection state :{connection!.State}");
                              
                             /* while (connection?.State != HubConnectionState.Connected)
                              { }*/
                              await connection!.InvokeAsync("JoinConferenceMeeting", new JoinMeetingRequest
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
                    public async Task LeaveMeeting() 
                    {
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
                              await ClearMeetingProperties();
                              if(FallBackUrl is null || FallBackUrl == string.Empty) 
                              {
                                        await GetMeeting(UserName, UserId);
                              }
      
                              RouterRtpCapabilites = string.Empty;
                              SendTransportAvailable = false;
                              RecvTransportAvailable = false;
                              
                              MeetingVM!.IsWaitingRoom = true;
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              if (FallBackUrl is not null && FallBackUrl != string.Empty) 
                              {
                                        await Redirect();
                              }
                              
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
                    public async Task ClearMeetingProperties() 
                    {
                              if(MeetingVM is null) 
                              {
                                        return;
                              }
                              MeetingVM.Participants.Clear();
                              MeetingVM.JoinedParticipants.Clear();
                              MeetingVM.MemberTracks.Clear();
                              UserName = MeetingVM.MeetingParticipant.UserName;
                              UserId = MeetingVM.MeetingParticipant.UserId;
                              MeetingVM.MeetingParticipant = new MeetingParticipantEntity();
                              var meeting= new MeetingEntity() { Id =MeetingVM.Meeting.Id,Title=MeetingVM.Meeting.Title};
                              MeetingVM.Meeting = meeting;
                              MeetingVM.IsJoining = false;
                              MeetingVM.IsWaitingRoom = true;
                              

                    }

                    public async Task ToWaitingRoom() 
                    {
                              MeetingVM!.IsJoining = true;
                    }

                    public async Task CloseStreamsAndTracks() 
                    {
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
                                        await CameraStream.DisposeAsync();
                                        CameraStream = null;
                              }
                              if(ScreenStream is not null) 
                              {
                                        await ScreenStream.DisposeAsync();
                                        ScreenStream = null;
                              }
                    }

                    public async Task JSCleanMeetingObjects()
                    {
                              await JSModule.InvokeVoidAsync("LeaveMeetingCleanup");
                    }
                    public async Task OpenScreen()
                    {
                              ScreenStream = await GetScreenShareMediaAsync();
                              OnScreenStreamReady.Invoke(this, new ParticipantStreamArgs {Stream=ScreenStream });
                              
                    }

                    public async Task OpenMedia() 
                    {
                              await GetUserMediaAsync(MeetingVM.AudioDeviceId, MeetingVM.VideoDeviceId);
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
                              Console.WriteLine("Showing CameraStream");
                              if (CameraStream is not null)
                              {
                                        await JSModule.InvokeVoidAsync("ShowWaitingRoomStream",CameraStream);
                              }
                    }
                    public async Task StreamUserMedia() 
                    {
                              if (CameraStream is not null)
                              {
                                        Console.WriteLine("StreamUserMedia()");
                                      await ProduceVideoAsync(CameraStream);

                                        Console.WriteLine("Producing audio.....");
                                        await ProduceAudioAsync(CameraStream);
                              }
                    }
                    public async Task StreamScreenMedia()
                    {
                              Console.WriteLine("StreamScreenMedia()");
                              if (ScreenStream is not null)
                              {
                                        await ProduceVideoAsync(ScreenStream);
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
