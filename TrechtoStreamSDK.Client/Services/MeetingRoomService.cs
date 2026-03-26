using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Application.Service;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.IService;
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
                    public string RouterRtpCapabilities { get; set; }=string.Empty;
                    public string BaseUrl { get; set; } = string.Empty;
                    HubConnection? connection;
                    MeetingViewModel? MeetingVM { get; set; }
                    IJSRuntime JSRuntime { get; set; }
                    public IJSObjectReference? CameraStream { get; set; }
                    public IJSObjectReference? ScreenStream { get; set; }

                    DotNetObjectReference<MeetingRoomService> MeetingRoomServiceJSRef { get; set; }
                    public void LoadJS( IJSRuntime JS)
                    {
                              JSRuntime = JS;
                              MeetingRoomServiceJSRef=DotNetObjectReference.Create(this);
                    }
                    public async Task LoadServiceJSRef()
                    {
            
                             await JSModule.InvokeVoidAsync("LoadMeetingRoomService", MeetingRoomServiceJSRef);
                              
                    }
                    [DynamicDependency(nameof(MeetingRoomService))]
                    public MeetingRoomService(MeetingViewModel meetingVM) 
                    {
                              MeetingVM = meetingVM;
                    }

                    public async Task ConnectToServer(string authToken) 
                    {
                              BaseUrl = "http://localhost:5181/";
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
                    
                    //Dictionary<string, string> StreamProduceIds = new Dictionary<string, string>() { {"camera","" },{"mic","" },{ "screen" ,""},{"screen-audio","" } };
                    
                    public async Task SendStreams() 
                    {

                    }
                    public async Task LoadParticipantStreams() 
                    {

                    }
                    
                    public void SetupHandlers() 
                    {
                        
                              connection.On<ClientConsumerRtpResponse>(ClientMethods.ReceiveConsumerParameters, async response => 
                              {
                                        await  CreateConsumerAsync(response.ParticipantId,response.Kind, response.ConsumerId,response.ProducerId, response.RtpParameters);
                              });

                              connection.On<ProducerAvailableResponse>(ClientMethods.ReceiveProducerAvailable, async response =>
                              {
                                        if (RecvTransportAvailable) 
                                        {
                                                  var rtpCapabilities = await GetRtpCapabilites();
                                                  await InvokeCreateConsumer(rtpCapabilities, response.ProducerId, response.Kind);
                                        }

                              });
                              
                              connection.On<MemberJoinedResponse>(ClientMethods.ReceiveMemberJoined, async response =>
                              {
                                        if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(response.Participant.Id) == false)
                                        {
                                                  MeetingVM.JoinedParticipants.Add(response.Participant);
                                        }
                                       /*
                                        * Invoke OnHostJoined
                                        */
                                        if (response.Participant.Id == MeetingVM.Meeting.HostId)
                                        {
                                                  OnHostJoined?.Invoke(this,EventArgs.Empty);
                                        }
                                        /*
                                        Create consumer for Audio and VIdeo
                                         */
                                        if (response.Participant.Camera) 
                                        {
                                                  
                                        }
                              });
                              
                              connection.On<MemberLeftResponse>(ClientMethods.ReceiveParticipantLeft, response =>
                              {
                                        if (MeetingVM.JoinedParticipants.Select(x => x.Id).Contains(response.ParticipantId))
                                        {
                                                  MeetingVM.JoinedParticipants.Remove(MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id==response.ParticipantId));
                                        }
                                        if (response.ParticipantId == MeetingVM.Meeting.HostId)
                                        {
                                                  OnHostLeft?.Invoke(this, EventArgs.Empty);
                                        }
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

                              connection.On<ClientTransportParamsResponse>(ClientMethods.TransportParameters, async response =>
                              {
                                        Console.WriteLine($"Received Transport params in Client : {JsonSerializer.Serialize(response)}");
                                       await  ProcessTransportParamsAsync(response.IsReceiver,response.Params.TransportParameters);
                                        if (SendTransportAvailable) 
                                        {
                                                  await StreamUserMedia();
                                        }
                                        if (RecvTransportAvailable) 
                                        {
                                                  await InvokeGetParticipantProducers();
                                        }
                              });
                              
                              connection.On<MembersStreamProducersResponse>( ClientMethods.ReceiveMeetingProducers,async response => 
                              {
                                        var rtpCapabilities = await GetRtpCapabilites();
                                        if(rtpCapabilities is null) 
                                        
                                        {
                                                  throw new Exception("rtpCapabilities is null");
                                        }
                                        foreach (var participant in response.ParticipantProducers.Where(x=>x.ParticipantId!=MeetingVM.MeetingParticipant.Id)) 
                                        {
                                                  var member = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == participant.ParticipantId);
                                                  member.ProducerTracks = new ParticipantProducerTracks
                                                  {
                                                            ParticipantId = participant.ParticipantId,
                                                            AudioProducerId = participant.AudioProduceId,
                                                            SecondaryAudioProducerId = participant.SecondaryAudioProduceId,
                                                            VideoProducerId = participant.VideoProduceId,
                                                  };
                                                  
                                                  //CreateConsumerAsync()
                                                  if (participant.AudioProduceId != string.Empty)
                                                  {
                                                            await InvokeCreateConsumer(rtpCapabilities, participant.AudioProduceId,"audio");
                                                  }
                                                  if (participant.SecondaryAudioProduceId != string.Empty)
                                                  {
                                                            await InvokeCreateConsumer(rtpCapabilities, participant.SecondaryAudioProduceId,"audio");
                                                  }
                                                  if (participant.VideoProduceId != string.Empty) 
                                                  {
                                                            await InvokeCreateConsumer(rtpCapabilities, participant.VideoProduceId,"video");
                                                  }


                                        }
                                        MeetingVM.IsJoining = response.ParticipantProducers.Where(x => x.ParticipantId != MeetingVM.MeetingParticipant.Id)
                                        .All(x => x.AudioProduceId == string.Empty  
                                        && x.VideoProduceId == string.Empty 
                                        && x.SecondaryAudioProduceId == string.Empty);
                              });
                              
                              connection.On<ParticipantStreamToggleResponse>(ClientMethods.ReceiveMemberStreamToggle, response =>
                              {
                              });
                              
                              connection.On<JoinMeetingResponse>(ClientMethods.ReceiveMeeting, async response =>
                              {
                                        //Console.WriteLine($"Meeting Received:  {JsonSerializer.Serialize(response)}");
                                        MeetingVM.JoinedParticipants = response.Participants;
                                        MeetingVM.MeetingParticipant = response.Participants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        MeetingVM.Meeting = response.Meeting;
                                        OnMeetingLoaded.Invoke(this, EventArgs.Empty);
                              });
                              
                              connection.On<JoinMeetingResponse>(ClientMethods.JoinSuccess, async response =>
                              {
                                        Console.WriteLine($"Meeting Joined: {JsonSerializer.Serialize(response)}");

                                        //Set the meeting parameters
                                        MeetingVM.JoinedParticipants = response.Participants;
                                        MeetingVM.MeetingParticipant = response.Participants.FirstOrDefault(x => x.Id == response.ParticipantId);
                                        MeetingVM.Meeting = response.Meeting;

                                        await ConnectChat();

                                        await LoadServiceJSRef();
                                        Console.WriteLine($"JSModule is null on join : {JSModule is null}");
                                        await CreateDeviceAsync();
                                   
                                        //Set the Participants
                                        MeetingVM.Participants.Clear();
                                        MeetingVM.Participants.AddRange(response.Participants.Select(x => new ParticipantModel { IsAudioEnabled = x.Mic, IsVideoEnabled = x.Camera, ProducerTracks = response.ProducerStreams.FirstOrDefault(part => part.ParticipantId == x.Id) }));

                                       await  OpenMedia();
                                        await connection.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest { MeetingId = MeetingVM.Meeting.Id, RtpCapabilities = string.Empty });
                                        OnUserJoined.Invoke(this, EventArgs.Empty);
                              });
                    }
                    [JSInvokable]
                    public async Task AddMemberTrack(string participantid, string kind, string consumerid,string producerid,IJSObjectReference track)
                    {
                              var participant=MeetingVM.Participants.Where(x => x.ParticipantId == participantid).FirstOrDefault();
                              participant.Connecting = false;
                              participant.Connected = false;
                              MeetingVM.MemberTracks.Add(new MemberTracks { Kind = kind, TrackJSObject = track, ParticipantId = participantid, ProducerId = producerid });
                              MeetingVM.IsJoining = MeetingVM.Participants.All((x)=>x.Connected);
                    }
                    public async Task ConnectChat() 
                    {
                             await connection.InvokeAsync("ChatRoomSubscribe", 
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
                    }
                    public async Task ConnectionReconnected(string e) 
                    {
                    }
                    public async Task ConnectionReconnecting(Exception e) 
                    {

                    }
                    [JSInvokable]
                    public async Task ForwardDtlsParams(bool isreceiver,string dtlsparams) 
                    {
                              await connection.InvokeAsync("ForwardDTLSParamaters", new DtlsParametersRequest 
                              {
                                        DtlsParameters= dtlsparams,
                                        IsReceiver= isreceiver,
                                        MeetingId=MeetingVM.Meeting.Id,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public async Task RequestMediaRecvTransport() 
                    {
                              await connection.InvokeAsync("CreateParticipantTransport",new  ParticipantTransportRequest
                                        {
                                        MeetingId=MeetingVM.Meeting.Id,
                                        IsReceiver=true,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public async Task RequestMediaSendTransport()
                    {
                              await connection.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest
                              {
                                        MeetingId = MeetingVM.Meeting.Id,
                                        IsReceiver = false,
                                        ParticipantId = MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public async Task SendMessage(string message)
                    {
                              if (connection.State == HubConnectionState.Connected)
                              {
                                        if(MeetingVM is null) 
                                        {
                                                  return;
                                        }
                                        await connection.InvokeAsync(ServerHubMethods.SendMeetingMessage,
                                                  new SendMessageRequest {ChatRoomId=MeetingVM.Meeting.ChatRoomId,
                                                            Message= message,
                                                            MeetingId=MeetingVM.Meeting.Id,
                                                            SenderId=MeetingVM.MeetingParticipant.Id,
                                                            SenderUserName=MeetingVM.MeetingParticipant.UserName,
                                                            Timestamp=DateTimeOffset.UtcNow
                                                 
                                                  });
                              } 
                    }
                    public async Task GetMeeting(string username, string userid)
                    {

                              Console.WriteLine($" Connection state :{connection.State}");

                              /* while (connection?.State != HubConnectionState.Connected)
                               { }*/
                              await connection.InvokeAsync("GetMeetingConference", new GetMeetingRequest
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
                             
                              Console.WriteLine($" Connection state :{connection.State}");
                              
                             /* while (connection?.State != HubConnectionState.Connected)
                              { }*/
                              await connection.InvokeAsync("JoinConferenceMeeting", new JoinMeetingRequest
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
                    public async Task LeaveMeeting() 
                    {
                              await connection.InvokeAsync("LeaveConferenceMeeting",
                                        new MeetingLeaveRequest 
                              {
                                        UserId=MeetingVM.MeetingParticipant.UserId,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id,
                                        MeetingId =MeetingVM.Meeting.Id,
                              });
                    }

                    public async Task OpenScreen()
                    {
                              ScreenStream = await GetScreenShareMediaAsync();
                              OnScreenStreamReady.Invoke(this, new ParticipantStreamArgs {Stream=ScreenStream });
                              
                    }

                    public async Task OpenMedia() 
                    {
                              CameraStream = await GetUserMediaAsync(MeetingVM.AudioDeviceId, MeetingVM.VideoDeviceId);
                              OnUserStreamReady.Invoke(this, new ParticipantStreamArgs { Stream = CameraStream });
                    }

                    public async Task StreamUserMedia() 
                    {
                              await ProduceVideoAsync(CameraStream);
                              await ProduceAudioAsync(CameraStream);
                    }
                    public async Task StreamScreenMedia()
                    {
                              await ProduceVideoAsync(ScreenStream);
                              await ProduceAudioAsync(ScreenStream);
                    }
                    public async Task StopStreamingMedia() 
                    {
                              await CloseVideoProducers();
                    }
                    public async Task StopStreamingScreen() 
                    {
                    }

                    public async Task StartRecording() 
                    {

                    }
          }

}
