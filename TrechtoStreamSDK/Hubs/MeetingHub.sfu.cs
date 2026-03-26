using Microsoft.AspNetCore.DataProtection.KeyManagement.Internal;
using Microsoft.AspNetCore.SignalR;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using Supabase.Gotrue;
using System.Text.Json;
using TrechtoStreamingSDK.Services;

namespace TrechtoStreamSDK.Hubs
{
          public partial  class MeetingHub
          {
                    public async override Task OnDisconnectedAsync(Exception? exception) 
                    {
                              Console.WriteLine($"User context.id : {Context.ConnectionId}");
                              var connection= ConnectionService.ConnectionCollection.Where(x => x.ConnectionId == Context.ConnectionId).FirstOrDefault();
                           
                              if(connection is not null) 
                              {
                                        Console.WriteLine($"User disconnected : {connection.UserId } {connection.ConnectionId}");
                                        ConnectionService.ConnectionCollection.Remove(connection);
                              }
                    }
                    public async Task ConnectMediaServer()
                    {
                              Console.WriteLine("Sfu connected");
                              await Groups.AddToGroupAsync(Context.ConnectionId, "server");
                    }

                    public async Task LoadRouterRtpCapabilities(RouterRtpCapabilitiesRequest request) 
                    {
                              Console.WriteLine($"Received router Rtp capabilities :  {request.RtpCapabilities} Meeting Id :{request.MeetingId}");
                              ConnectionService.MeetingSession.Add(new TrechtoStreamingSDK.Services.MeetingSession { Id = request.MeetingId, RouterRtpCapabilites = request.RtpCapabilities });
                              await Clients.Group(request.MeetingId).SendAsync(ClientMethods.ReceiveRouterRtpCapabilities, 
                                        new RouterRtpCapabilitiesResponse 
                                        {
                                                  RouterRtpCapabilities=request.RtpCapabilities
                                        });
                    }
                    private async Task CreateMeetingRouter() 
                    {
                              Console.WriteLine($"Creating meeting router  ...");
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
                              await Clients.Group("server").SendAsync("CreateParticipantTransport", request);
                    }
                    public async Task ToggleParticipantStream(ParticipantToggleStreamRequest request) 
                    {
                              

                    }
                    public async Task CreateClientConsumerRtpParams(ServerCreateConsumerRequest request)
                    {
                              await Clients.Group("server").SendAsync("CreateParticipantConsumer", request);
                    }

                    public async Task CreateClientProducerRtpParams(ServerCreateProducerRequest request)
                    {
                              await Clients.Group("server").SendAsync("CreateClientProducerRtpParams", request);
                    }

                    public async Task ReceiveClientTransportParamaters(ClientSenderTransportRequest request) 
                    {
                              var participantSession = ConnectionService.GetSession(participantid:request.Params.ParticipantId, meetingid: request.Params.MeetingId,true);
                              Console.WriteLine($"Received transport params for receiver : {JsonSerializer.Serialize(request)} {participantSession.Id} {participantSession.ConnectionId}" );
                              await Clients.Client(participantSession.ConnectionId).SendAsync(ClientMethods.TransportParameters,
                                        new ClientTransportParamsResponse {
                                        IsReceiver=request.IsReceiver,
                                        Params= request.Params }
                              );
                    } 

                    public async Task SetClientProducerAvailable(ParticipantProducerResultRequest request)
                    {
                              Console.WriteLine($"Producer available : {JsonSerializer.Serialize(request)}");
                              var participant=ConnectionService.GetSession(participantid:request.ParticipantId, meetingid: request.MeetingId,true);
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
                              await Clients.Group(request.MeetingId).SendAsync(ClientMethods.ReceiveProducerAvailable,
                                        new ProducerAvailableResponse
                                        {
                                                  Kind=request.IsAudio?"audio":"video", 
                                                  ProducerId = request.ProducerId, 
                                                  ParticipantId = request.ParticipantId 
                                        });
                    }

                    public async Task SetClientConsumerParams(ParticipantConsumerResultRequest request)
                    {
                              var participant = ConnectionService.GetSession(participantid: request.ParticipantId, meetingid: request.MeetingId, true);
                              await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.ReceiveConsumerParameters, new ClientConsumerRtpResponse { ParticipantId=request.ParticipantId,ProducerId = request.ProducerId, Kind = request.Kind, ConsumerId = request.ConsumerId, RtpParameters = request.RtpParameters });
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
                              var participants = ConnectionService.ConnectionCollection.Where(x => x.ProducerTracks.IsProducing).ToList();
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
                              // Console.WriteLine(JsonSerializer.Serialize(request));
                              Console.WriteLine("A user joined the meeting");
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var participant =  ConnectionService.ConnectionCollection.FirstOrDefault(x=>x.UserId==request.UserId);
                              Console.WriteLine(ConnectionService.MeetingSession.Where(x => x.Id == request.MeetingId).Any() == false);
                              Console.WriteLine(ConnectionService.MeetingSession.Count == 0);
                              if (ConnectionService.MeetingSession.Where(x => x.Id==request.MeetingId).Any() == false|| ConnectionService.MeetingSession.Count==0)
                              {
                                        Console.WriteLine($"Creating meeting router for meeting  : {request.MeetingId}");
                                        await Clients.Group("server").SendAsync("CreateMeetingRouter",request.MeetingId);
                              }

                              var participants =  ConnectionService.ConnectionCollection.Where(x=>x.MeetingId==request.MeetingId).ToList();
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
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
                                                  Screen = x.VideoEnabled,
                                                  Email = x.Email,
                                                  JoinTimeStamp = x.JoinTimeStamp.UtcDateTime,
                                                  MeetingId = x.MeetingId,
                                                  UserName = x.UserName,
                                                  UserId = x.UserId
                                        }).ToList(),
                                        ProducerStreams = participants.Select(x => x.ProducerTracks).ToList() 

                              });
                              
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
                    public async Task GetMeetingConference(GetMeetingRequest request) 
                    {
                              Console.WriteLine(request.UserId);
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var id = request.UserId;
                              if (user is not null)
                              {
                                        id = user.Id;
                              }
                              Console.WriteLine(id);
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
                              var participants = meetingparticipants.Select(x => new MeetingParticipantEntity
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

                              });

                    }
                    public async Task LeaveConferenceMeeting(MeetingLeaveRequest request)
                    {
                              var participantSession = ConnectionService.GetSession(participantid:request.ParticipantId,meetingid: request.MeetingId,true);
                              await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveParticipantLeft,new MemberLeftResponse{ Reason=MeetingLeaveReason.USER,ParticipantId=participantSession.ParticipantId,IsHost=false});
                    }
          }
          
}
