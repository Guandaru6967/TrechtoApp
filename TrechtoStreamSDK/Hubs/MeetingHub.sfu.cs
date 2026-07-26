using Microsoft.AspNetCore.DataProtection.KeyManagement.Internal;
using Microsoft.AspNetCore.SignalR;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.Repository.Implementation;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using Supabase.Gotrue;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Models;

namespace TrechtoStreamSDK.Hubs
{
          public partial  class MeetingHub
          {
                    public async override Task OnDisconnectedAsync(Exception? exception) 
                    {
                              AppLog.Log($"User context.id : {Context.ConnectionId}");
                              if (exception is not null)
                              {
                                        AppLog.Log($"Exception {exception!.Message} {exception is null} {exception!.HResult}");
                              }
                              var connection= ConnectionService.ConnectionCollection.Where(x => x.ConnectionId == Context.ConnectionId).FirstOrDefault();
                           
                              if(connection is not null) 
                              {
                                        AppLog.Log($"User disconnected : {connection.UserId } {connection.ConnectionId}");
                                        await Clients.GroupExcept(connection.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveParticipantLeft, new MemberLeftResponse { Reason = MeetingLeaveReason.DISCONNECT, ParticipantId=connection.ParticipantId  });
                                        await Clients.Group("server").SendAsync("CleanParticipant",new { ParticipantId = connection.ParticipantId, MeetingId = connection.MeetingId });
                                        ConnectionService.ConnectionCollection.Remove(connection);
                              }
                            /*  var meeting=ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == connection!.MeetingId);
                              if (meeting.HostId) 
                              {

                              }*/
                    }

                    public async Task RestoreUserMeetingSession(SessionRestoreRequest request) 
                    {
                              var name = request.UserName;
                       
                              var id = request.ParticipantId;
                          
                              AppLog.Log(id);
                              /*   if (ConnectionService.ConnectionCollection.Where(x => x.ConnectionId == Context.ConnectionId).Any()) 
                              {
                              }*/
                              var participantSession = ConnectionService.ConnectionCollection.FirstOrDefault(x => x?.ConnectionId == Context.ConnectionId);
                              if (participantSession is null)
                              {
                                        participantSession = new ParticipantSession
                                        {
                                                  Id = id,
                                                  ParticipantId = id,
                                                  UserName = "USR-" + request.UserName,
                                                  Email = request.Email,
                                                  UserId = id,
                                                  IsPresenting = false,
                                                  MeetingId = request.MeetingId,
                                                  ConnectionId = Context.ConnectionId,
                                                  JoinTimeStamp = DateTimeOffset.Now,
                                                  VideoEnabled = true,
                                                  AudioEnabled = true,
                                                  IsWaitingRoom = false,
                                                  ProducerTracks = new ParticipantProducerTracks(),
                                                  RecvTransportId = string.Empty,
                                                  SenderTransportId=string.Empty
                                        };
                                        ConnectionService.ConnectionCollection.Add(participantSession);
                              }
                              MeetingParticipantEntity participant = null;
                              if (participant is null)
                              {
                                        participant = new MeetingParticipantEntity
                                        {
                                                  Camera = false,
                                                  Id = id,
                                                  JoinTimeStamp = DateTime.UtcNow,
                                                  MeetingId = request.MeetingId,
                                                  UserId = request.ParticipantId,
                                                  Mic = true,
                                                  Screen = false,
                                                  UserName = request.UserName,
                                                  Email = request.Email
                                        };
                              }

                              var meetingparticipants = ConnectionService.GetMeetingPartcipants(request.MeetingId);
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              var participants = meetingparticipants.Where(x => x.IsWaitingRoom == false || x.ParticipantId == participant.Id).Select(x => new MeetingParticipantEntity
                              {

                                        Id = x.Id,
                                        Camera = x.VideoEnabled,
                                        Mic = x.AudioEnabled,
                                        Screen = x.IsPresenting,
                                        Email = x.Email,
                                        JoinTimeStamp = x.JoinTimeStamp.UtcDateTime,
                                        MeetingId = x.MeetingId,
                                        UserName = x.UserName,
                                        UserId = x.ParticipantId
                              }).ToList();
                              if (meetingparticipants.Where(x => x.IsWaitingRoom == false).Count() < 1)
                              {
                                        meeting.StartTime = DateTimeOffset.UtcNow;
                                        await MeetingsRepository.UpdateMeeting(meeting);
                              }
                              var meetingSettings = await MeetingsRepository.GetMeetingSettings(request.MeetingId);
                              
                              //var connection = ConnectionService.ConnectionCollection.Where(x => x.ParticipantId == request.ParticipantId && x.MeetingId==request.MeetingId).FirstOrDefault();
                              
                              if (participantSession is not null)
                              {
                                        AppLog.Log("clearing participant");
                                        await Clients.Group("server").SendAsync("CleanParticipant", new { ParticipantId = participantSession!.ParticipantId, MeetingId = participantSession!.MeetingId });
                              }
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.MeetingId);

                    }

                    public async Task ConnectMediaServer()
                    {
                              AppLog.Log("Sfu connected");
                              await Groups.AddToGroupAsync(Context.ConnectionId, "server");
                              
                              ConnectionService.MeetingSession.Clear();
                    }

                    public async Task LoadRouterRtpCapabilities(RouterRtpCapabilitiesRequest request) 
                    {
                              AppLog.Log($"Received router Rtp capabilities :  {request.RtpCapabilities} Meeting Id :{request.MeetingId}");
                              var meetingsession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                             if(meetingsession is not null) 
                              {
                                        meetingsession.RouterRtpCapabilites = request.RtpCapabilities;
                                        meetingsession.IsFetchingRtp = false;
                              }
                              //ConnectionService.MeetingSession.Add(new TrechtoStreamingSDK.Services.MeetingSession { Id = request.MeetingId, RouterRtpCapabilites = request.RtpCapabilities });
                              await Clients.Group(request.MeetingId).SendAsync(ClientMethods.ReceiveRouterRtpCapabilities, 
                                        new RouterRtpCapabilitiesResponse 
                                        {
                                                  RouterRtpCapabilities=request.RtpCapabilities
                                        });
                    }

                    private async Task CreateMeetingRouter() 
                    {
                              AppLog.Log($"Creating meeting router  ...");
                              await Clients.Group("server").SendAsync("CreateMeetingRouter");
                    }

                    public async Task ForwardDTLSParamaters(DtlsParametersRequest request) 
                    {
                              var participantSession = ConnectionService.GetSession(participantid:request.ParticipantId, meetingid: request.MeetingId,true);
                              await Clients.Group("server").SendAsync("ReceiveDTLSParameters", new { MeetingId = request.MeetingId, 
                                        ParticipantId = request.ParticipantId, 
                                        DtlsParameters = request.DtlsParameters,
                                        IsReceiver=request.IsReceiver });

                    }

                    public async Task CreateParticipantTransport(ParticipantTransportRequest request) 
                    {
                              AppLog.Log("Creating participant transport");
                              await Clients.Group("server").SendAsync("CreateParticipantTransport", request);
                    }

                    public async Task ToggleParticipantStream(ParticipantToggleStreamRequest request) 
                    {
                              

                    }

                    public async Task CreateClientConsumerRtpParams(ServerCreateConsumerRequest request)
                    {
                              AppLog.Log($"Client consumer params: {JsonSerializer.Serialize(request)}"); 
                              await Clients.Group("server").SendAsync("CreateClientConsumerRtpParams", request);
                    }

                    public async Task CreateClientProducerRtpParams(ServerCreateProducerRequest request)
                    {
                              await Clients.Group("server").SendAsync("CreateClientProducerRtpParams", request);
                    }

                    public async Task OnHostWaitingLobby(ParticipantWaitingRoomRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.MeetingId == request.MeetingId && x.ParticipantId==request.ParticipantId);
                              if(participant is not null) 
                              {
                                        participant.IsWaitingRoom = true;
                                       
                              }
                    }

                    public async Task ReceiveClientTransportParamaters(ClientSenderTransportRequest request) 
                    {
                              AppLog.Log("Received Client transport params from sfu server ");
                              var participantSession = ConnectionService.GetSession(participantid:request.Params.ParticipantId, meetingid: request.Params.MeetingId,true);
                              AppLog.Log("Participant session is null {}");
                              if (participantSession is not null)
                              {
                                        AppLog.Log($"Received transport params for receiver : {JsonSerializer.Serialize(request)} {participantSession.Id} {participantSession.ConnectionId}");
                                        await Clients.Client(participantSession.ConnectionId).SendAsync(ClientMethods.TransportParameters,
                                                  new ClientTransportParamsResponse
                                                  {
                                                            IsReceiver = request.IsReceiver,
                                                            Params = request.Params
                                                  }
                                        );
                              }
                    } 

                    public async Task SetClientProducerAvailable(ParticipantProducerResultRequest request)
                    {
                              AppLog.Log($"Producer available : {JsonSerializer.Serialize(request)}");
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.ParticipantId == request.ParticipantId && x.MeetingId==request.MeetingId);//, meetingid: request.MeetingId,true);
                              if (request.IsAudio)
                              {
                                        if (participant?.ProducerTracks.AudioProducerId == string.Empty)
                                        {
                                                  participant?.ProducerTracks.AudioProducerId = request.ProducerId;
                                        }
                                        else 
                                        {
                                                  participant?.ProducerTracks.SecondaryAudioProducerId = request.ProducerId;
                                        }
                                     
                              }
                              else 
                              {
                                        participant?.ProducerTracks.VideoProducerId = request.ProducerId;
                              }
                              await Clients.Client(participant?.ConnectionId).SendAsync(ClientMethods.ProducerSuccess, new MemberProduceSuccess 
                              {
                                        IsAudio=request.IsAudio,
                                        IsScreen=false
                              });
                              await Clients.GroupExcept(request.MeetingId , new List<string> { participant.ConnectionId}).SendAsync(ClientMethods.ReceiveProducerAvailable , new ProducerAvailableResponse
                                        {
                                                  Kind=request.IsAudio?"audio":"video", 
                                                  ProducerId = request.ProducerId, 
                                                  ParticipantId = request.ParticipantId 
                                        });
                    }

                    public async Task SetClientConsumerParams(ParticipantConsumerResultRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.ParticipantId == request.ParticipantId && x.MeetingId==request.MeetingId);
                              AppLog.Log($"Client consumer params return : {JsonSerializer.Serialize(request)}  {JsonSerializer.Serialize(participant)}");
                              if (participant is not null)
                              {
                                        await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.ReceiveConsumerParameters, new ClientConsumerRtpResponse 
                                        {
                                                  ParticipantId = request.MemberId, 
                                                  ProducerId = request.ProducerId,
                                                  Kind = request.Kind, 
                                                  ConsumerId = request.ConsumerId,
                                                  RtpParameters = request.RtpParameters ,
                                                  
                                        });
                              }
                    }

                    public async Task GetMeetingRouterRtpCapabilities(RouterRtpCapabilitiesRequest request)
                    {
                              var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                              if (meetingSession is not null)
                              {
                                        var routerRtpCapabilities = meetingSession.RouterRtpCapabilites;
                                         await Clients.Caller.SendAsync(ClientMethods.ReceiveRouterRtpCapabilities, new RouterRtpCapabilitiesResponse { RouterRtpCapabilities = routerRtpCapabilities });
                              } 
                    }

                    public async Task GetParticipantProducers(MembersStreamProducersRequest request) 
                    {
                              var participants = ConnectionService.ConnectionCollection.Where(x => x.ProducerTracks.IsProducing && x.MeetingId==request.MeetingId).ToList();
                              await  Clients.Caller.SendAsync(ClientMethods.ReceiveMeetingProducers, new MembersStreamProducersResponse 
                            {
                                      ParticipantProducers=participants.Select(x=>new ParticipantProducerResponse 
                                      { 
                                                ParticipantId=x.ParticipantId,
                                                AudioProduceId=x.ProducerTracks.AudioProducerId,
                                                SecondaryAudioProduceId = x.ProducerTracks.SecondaryAudioProducerId,
                                                VideoProduceId = x.ProducerTracks.VideoProducerId,
                                                
                                      }).ToList()
                            });
                    }

                    public async Task JoinConferenceMeeting(JoinMeetingRequest request)
                    {
                              RecordSessionComplete(request.UserId);
                              // AppLog.Log(JsonSerializer.Serialize(request));
                              var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x=>x.Id==request.MeetingId);
                              if(meetingSession is null) 
                              {
                                        meetingSession = new MeetingSession { Id = request.MeetingId, IsFetchingRtp = false };
                                        ConnectionService.MeetingSession.Add(meetingSession);
                              }
                              AppLog.Log($"A user {request.UserId} joined the meeting");
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var participant =  ConnectionService.ConnectionCollection.FirstOrDefault(x=>x.UserId==request.UserId);
                              if(participant is null) 
                              {
                                        return;
                              }
                              participant.VideoEnabled = request.MemberSettings.VideoEnabled;
                              participant.AudioEnabled = request.MemberSettings.AudioEnabled;
                              participant.IsWaitingRoom = false;
                              AppLog.Log(ConnectionService.MeetingSession.Where(x => x.Id == request.MeetingId).Any() == false);
                              AppLog.Log(ConnectionService.MeetingSession.Count == 0);
                              if (ConnectionService.MeetingSession.Where(x => x.Id==request.MeetingId && (x.IsFetchingRtp==false&& x.RouterRtpCapabilites==string.Empty)).Any())
                              {
                                        AppLog.Log($"Creating meeting router for meeting  : {request.MeetingId}");
                                        //ConnectionService.MeetingSession.Add(meetingSession);
                                        meetingSession.IsFetchingRtp = true;
                                        await Clients.Group("server").SendAsync("CreateMeetingRouter", request.MeetingId);
                              }

                              var participants =  ConnectionService.ConnectionCollection.Where(x=>x.MeetingId==request.MeetingId && x.IsWaitingRoom==false).ToList();
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                             var meetingMessages=await MeetingsRepository.GetMeetingChat(meeting.ChatRoomId);
                              await Clients.Caller.SendAsync(ClientMethods.JoinSuccess, new JoinMeetingResponse
                              {
                                        Meeting = new MeetingEntity
                                        {
                                                  Id = meeting.Id,
                                                  ChatRoomId = meeting.ChatRoomId,
                                                  Duration = meeting.Duration,
                                                  Description = meeting.Description,
                                                  EndTime = meeting.EndTime,
                                                  PassCode = meeting.PassCode,
                                                  Title = meeting.Title,
                                                  TimeStamp = meeting.TimeStamp,
                                                  StartTime = meeting.StartTime,
                                                  HostId = meeting.HostId,
                                                  IsHostFirstProtocol = meeting.IsHostFirstProtocol
                                        },
                                        ParticipantId = participant.Id,
                                        Participants = participants.Select(x => new MeetingParticipantEntity
                                        {

                                                  Id = x.Id,
                                                  Camera = x.VideoEnabled,
                                                  Mic = x.AudioEnabled,
                                                  Screen = x.IsPresenting,
                                                  Email = x.Email,
                                                  JoinTimeStamp = x.JoinTimeStamp.UtcDateTime,
                                                  MeetingId = x.MeetingId,
                                                  UserName = x.UserName,
                                                  UserId = x.UserId
                                        }).ToList(),
                                        ProducerStreams = participants.Select(x => x.ProducerTracks).ToList() ,
                                        RouterRtpCapabilities = meetingSession.RouterRtpCapabilites,
                                        ChatMessages= meetingMessages.Select(x=> new ChatMessageEntity 
                                        {
                                                  Id = x.Id,
                                                  ChatRoomId = x.ChatRoomId,
                                                  Message = x.Message,
                                                  SenderId = x.SenderId,
                                                  SenderName = x.SenderName,
                                                  TimeStamp = x.TimeStamp,
                                                  IsHtmlMessage=false,
                                                  
                                        }).ToList()


                              });
                            //  await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId}).SendAsync(ClientMethods.ReceiveMemberJoined,new MemberJoinedResponse { Participant=new MeetingParticipantEntity { Id=participant.Id,UserName=participant.UserName,Camera=participant.VideoEnabled,Mic=participant.AudioEnabled,UserId=participant.UserId,Email=participant.Email,JoinTimeStamp=participant.JoinTimeStamp.UtcDateTime,MeetingId=participant.MeetingId} });
                              
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.MeetingId);
                              
                              await Clients.GroupExcept(meeting.Id, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveMemberJoined, new MemberJoinedResponse
                              {
                                      Participant=new MeetingParticipantEntity 
                                      {
                                                Id=participant.Id,
                                                UserId=participant.UserId,
                                                Email=participant.Email,
                                                Camera=participant.VideoEnabled,
                                                Mic=participant.AudioEnabled,
                                                 JoinTimeStamp=participant.JoinTimeStamp.UtcDateTime,
                                                 MeetingId=participant.MeetingId,
                                                 Screen=participant.IsPresenting,
                                                 UserName=participant.UserName,
                                                 
                                      },
                              });
                         
                          
                     }

                    public async Task ToggleMemberTrack(MemberStreamToggleRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.ParticipantId == request.ParticipantId);
                              if (participant is not null)
                              {
                                        participant.AudioEnabled = request.Audio;
                                        participant.VideoEnabled = request.Video;
                                        await Clients.GroupExcept(request.MeetingId, new List<string> { }).SendAsync(ClientMethods.ReceiveMemberTrackToggle, new MemberStreamToggleResponse
                                        {
                                                  Audio = request.Audio,
                                                  Video = request.Video,
                                                  ParticipantId = request.ParticipantId
                                        });
                              }

                    }

                    public async Task MessageHost(MessageHostRequest request)
                    {
                              AppLog.Log($"Received host message {JsonSerializer.Serialize(request)}");
                              var messageSchema = new ChatRoomMessageSchema()
                              {
                                        Id = Guid.NewGuid().ToString(),
                                        ChatRoomId = request.ChatRoomId,
                                        Message = request.Message,
                                        IsHtmlMessage = false,
                                        SenderName = request.SenderUserName,
                                        TimeStamp = request.Timestamp,
                                        SenderId = request.SenderId

                              };

                              var message = new SendMessageResponse
                              {
                                        Id = messageSchema.Id,
                                        ChatRoomId = request.ChatRoomId,
                                        Message = request.Message,
                                        SenderId = request.SenderId,
                                        SenderUserName = request.SenderUserName,
                                        TimeStamp = request.Timestamp,

                              };

                              await Clients.Group(request.HostId).SendAsync(ClientHubMethods.ReceiveMeetingMessage, message);
                              await Clients.Caller.SendAsync(ClientHubMethods.ReceiveMeetingMessage, message);
                              await MeetingsRepository.AddChatMessage(messageSchema);

                    }

                    public async Task ChatRoomSubscribe(ChatSubscrptionRequest request)
                    {

                              await Groups.AddToGroupAsync(Context.ConnectionId, request.ChatRoomId);
                              await MeetingsRepository.AddChatRoomMember(new ChatRoomMember { Id = Guid.NewGuid().ToString(), MemberId = request.UserId, ChatRoomId = request.ChatRoomId });

                    }
                    /// <summary>
                    ///Invoked by host to create a host group session.
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    public async Task HostSubscribe(HostSubscriptionRequest request)
                    {
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.HostId);
                    }

                    public async Task SendMeetingMessage(SendMessageRequest request)
                    {
                              AppLog.Log(JsonSerializer.Serialize(request));
                              var messageSchema = new ChatRoomMessageSchema()
                              {
                                        Id = Guid.NewGuid().ToString(),
                                        ChatRoomId = request.ChatRoomId,
                                        Message = request.Message,
                                        IsHtmlMessage = false,
                                        SenderName = request.SenderUserName,
                                        TimeStamp = request.Timestamp,
                                        SenderId = request.SenderId

                              };
                              await Clients.Group(request.ChatRoomId).SendAsync(ClientMethods.ReceiveMessage,  new SendMessageResponse
                                        {
                                                  Id = messageSchema.Id,
                                                  ChatRoomId = request.ChatRoomId,
                                                  Message = request.Message,
                                                  SenderId = request.SenderId,
                                                  SenderUserName = request.SenderUserName,
                                                  TimeStamp = request.Timestamp,
                                        });
                              await MeetingsRepository.AddChatMessage(messageSchema);
                    }
                    
                    public async Task GetMeetingConference(GetMeetingRequest request) 
                    {
                              AppLog.Log(request.UserId);
                              
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var name =request.UserId.Length<4? Guid.NewGuid().ToString().Substring(0,4) : request.UserId.Substring(0, Math.Min(4, request.UserId.Length - 1));
                              request.UserName = request.UserName == string.Empty ? name : request.UserName;
                              var id = request.UserId;
                              if (user is not null)
                              {
                                        id = user.Id;
                              }
                              AppLog.Log(id);
                              /*   if (ConnectionService.ConnectionCollection.Where(x => x.ConnectionId == Context.ConnectionId).Any()) 
                              {
                              }*/
                              var participantSession = ConnectionService.ConnectionCollection.FirstOrDefault(x => x?.ConnectionId == Context.ConnectionId);
                              if(participantSession is null) 
                              {
                                        participantSession = new ParticipantSession
                                        {
                                                  Id = id,
                                                  ParticipantId=id,
                                                  UserName = user is null ? "USR-" + request.UserName : user.UserName,
                                                  Email = user is null ? request.UserName : user.Email,
                              UserId=id,
                                                  IsPresenting=false,
                                                  MeetingId=request.MeetingId,
                                                  ConnectionId=Context.ConnectionId,
                                                  JoinTimeStamp=DateTimeOffset.Now,
                                                  VideoEnabled=true,
                                                  AudioEnabled=true,

                                        };
                                        ConnectionService.ConnectionCollection.Add(participantSession);
                              }
                              MeetingParticipantEntity participant = null;
                              if (participant is null)
                              {
                                        participant = new MeetingParticipantEntity
                                        {
                                                  Camera = false,
                                                  Id = id,
                                                  JoinTimeStamp = DateTime.UtcNow,
                                                  MeetingId = request.MeetingId,
                                                  UserId = id,
                                                  Mic = true,
                                                  Screen = false,
                                                  UserName = user is null ? "USR-" + request.UserName : user.UserName,
                                                  Email = user is null ? request.UserName : user.Email
                                        };    
                              }

                              var meetingparticipants = ConnectionService.GetMeetingPartcipants(request.MeetingId);
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              var participants = meetingparticipants.Where(x=> x.IsWaitingRoom == false || x.ParticipantId==participant.Id).Select(x => new MeetingParticipantEntity
                              {

                                        Id = x.Id,
                                        Camera = x.VideoEnabled,
                                        Mic = x.AudioEnabled,
                                        Screen = x.IsPresenting,
                                        Email = x.Email,
                                        JoinTimeStamp = x.JoinTimeStamp.UtcDateTime,
                                        MeetingId = x.MeetingId,
                                        UserName = x.UserName,
                                        UserId = x.UserId
                              }).ToList();
                              if (meetingparticipants.Where(x => x.IsWaitingRoom == false).Count() <1)
                              {
                                        meeting.StartTime = DateTimeOffset.UtcNow;
                                        await MeetingsRepository.UpdateMeeting(meeting);
                              }
                              var meetingSettings= await MeetingsRepository.GetMeetingSettings(request.MeetingId);
                              //AppLog.Log(JsonSerializer.Serialize(meetingSettings));
                              await Clients.Caller.SendAsync(ClientMethods.ReceiveMeeting, new JoinMeetingResponse
                              {
                                        Meeting = new MeetingEntity
                                        {
                                                  Id = meeting.Id,
                                                  ChatRoomId = meeting.ChatRoomId,
                                                  Duration = meeting.Duration,
                                                  Description = meeting.Description,
                                                  EndTime = meeting.EndTime,
                                                  PassCode = meeting.PassCode,
                                                  Title = meeting.Title,
                                                  TimeStamp = meeting.TimeStamp,
                                                  StartTime = meeting.StartTime,
                                                  HostId = meeting.HostId,
                                                  IsHostFirstProtocol = meeting.IsHostFirstProtocol
                                        },
                                        ParticipantId = participant.Id,
                                        Participants =participants,
                                        Settings = meetingSettings is not null ? new MeetingSettings()
                                        {
                                                  AudioEnabled = meetingSettings.AudioEnabled,
                                                  HandRaisingEnabled = meetingSettings.HandRaisingEnabled,
                                                  Id = meetingSettings.Id,
                                                  JoiningCriteria = meetingSettings.JoiningCriteria,
                                                  MeetingChatMode = meetingSettings.MeetingChatMode,
                                                  MeetingId = meetingSettings.MeetingId,
                                                  RecordEnabled = meetingSettings.RecordEnabled,
                                                  ScreenEnabled = meetingSettings.ScreenEnabled,
                                                  VideoEnabled = meetingSettings.VideoEnabled
                                        }:new MeetingSettings() { MeetingId=request.MeetingId,MeetingChatMode=MeetingChatMode.HOSTONLY}

                              });

                    }

                    public async Task MemberScreenPresent(MemberScreenPresentRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.ParticipantId == request.ParticipantId);
                              participant!.IsPresenting = request.Action ;
                              AppLog.Log($"Toggling Screen Presenting :{participant is null}{request.Action} {request.ParticipantId}");
                              await Clients.Group(request.MeetingId).SendAsync(ClientMethods.ReceiveMemberPresent , new MemberScreenPresentResponse {Action=request.Action,ParticipantId=request.ParticipantId,VideoProducerId=request.VideoProducerId,AudioProducerId=request.AudioProducerId});
                    }
                    public async Task ClearMeetingParameters(MeetingRequest request) 
                    {
                              var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                              if (meetingSession is not null)
                              {
                                        AppLog.Log($"Sfu requested clearing meeting of id {request.MeetingId}");
                                        ConnectionService.MeetingSession.Remove(meetingSession);
                                        await Clients.Group("server").SendAsync("ClearMeeting", new { MeetingId = request.MeetingId });

                              }
                    }
                    public async Task LeaveConferenceMeeting(MeetingLeaveRequest request)
                    {
                              var participantSession = ConnectionService.ConnectionCollection.FirstOrDefault(x=>x.ParticipantId== request.ParticipantId && x.MeetingId==request.MeetingId);

                              // Cleanup transports
                              if (participantSession is null) return;

                              // Reset producer IDs
                              participantSession.ProducerTracks = new ParticipantProducerTracks
                              {
                                        AudioProducerId = string.Empty,
                                        SecondaryAudioProducerId = string.Empty,
                                        VideoProducerId = string.Empty
                              };

                              // Optionally, remove any consumer/transport info stored in session
                              await Clients.Group("server").SendAsync("CleanParticipant", new BaseServerRequestParams { MeetingId =request.MeetingId, ParticipantId = request.ParticipantId });

                              AppLog.Log($"Cleaned up transports for participant {request.ParticipantId} in meeting {request.MeetingId}");

                              // Notify the client that cleanup is done
                            /*  await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.LeaveSuccess, new
                              {
                                        ParticipantId = participantId,
                                        MeetingId = meetingId
                              });*/
                              // Notify others
                              await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId })
                                  .SendAsync(ClientMethods.ReceiveParticipantLeft, new MemberLeftResponse
                                  {
                                            Reason = MeetingLeaveReason.USER,
                                            ParticipantId = participantSession.ParticipantId,
                                            IsHost = false
                                  });
                              
                              // Remove from collection
                              ConnectionService.ConnectionCollection.Remove(participantSession);
                              
                            //  RecordSessionComplete(participantSession.UserId);
                              if (ConnectionService.ConnectionCollection.Where(x => x.MeetingId == request.MeetingId).Count()==0) 
                              {
                                        var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                                        if (meetingSession is not null)
                                        {
                                                  ConnectionService.MeetingSession.Remove(meetingSession);
                                                  await Clients.Group("server").SendAsync("ClearMeeting", new  { MeetingId = request.MeetingId});

                                        }
                              }
                    }
          }
          
}
