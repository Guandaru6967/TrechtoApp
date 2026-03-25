using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using StreamingSDK.Application;
using StreamingSDK.Application.Repository.Implementation;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using StreamingSDK.Domain.IService;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Utilis;

namespace TrechtoStreamSDK.Hubs
{
          public partial class MeetingHub : Hub
          {
                    protected IUserRepository UserRepository { get; set; }
                    /// <summary>
                    /// ConnectionId->UserId
                    /// </summary>

                    protected Dictionary<string, string> WebRTCOfferDictionary { get; } = new Dictionary<string, string>();
                    protected IMeetingsRepository MeetingsRepository { get; set; }
                    protected IHubConnectionService ConnectionService { get; set; }
                    protected RecordingSingleton RecordSingleton { get; set; }
                    protected IMemoryCache MemoryCache;
                   
                    public MeetingHub(IMemoryCache cache, IUserRepository userRepository, IMeetingsRepository meetingsRepository, IHubConnectionService connectionService, RecordingSingleton recordSingleton)
                    {
                              UserRepository = userRepository;
                              MeetingsRepository = meetingsRepository;
                              //AppLog.Log("Meeting Hub initialized");
                              MemoryCache = cache;
                              ConnectionService = connectionService;
                              RecordSingleton = recordSingleton;
                    }

                    public async override Task OnConnectedAsync()
                    {
                              await base.OnConnectedAsync();
                              AppLog.Log($"{Context.UserIdentifier} has connected  ");


                    }

                    private async Task RemoveUserSession(string userid)
                    {
                              var userSession = ConnectionService.GetSession(userId: userid);
                              if (userSession is not null)
                              {
                                        var participant = await MeetingsRepository.GetParticipant(userSession.UserId, userSession.MeetingId);
                                        if (participant is null)
                                        {
                                                  return;
                                        }
                                        var meeting = await MeetingsRepository.GetMeeting(participant.MeetingId);
                                        try
                                        {
                                                  await Groups.RemoveFromGroupAsync(Context.ConnectionId, userSession.UserId);
                                        }
                                        catch { }
                                        AppLog.Log($"{userSession.UserId} has disconnected because of  ");


                                        if (meeting.HostId != participant.UserId)
                                        {
                                                  return;
                                        }
                                        /*  var participants = await MeetingsRepository.GetUserMeetingParticipants(userSession.MeetingId);
                                          Parallel.ForEach(participants.ToList(), async partcipant =>
                                          {

                                          });*/
                                        var user = await UserRepository.GetUserbyId(userSession.UserId);
                                        if (user is not null)
                                        {
                                                  if (user.Role == "anonymous-user")
                                                  {
                                                            await UserRepository.DeleteUser(user);
                                                  }
                                        }
                                        if (participant is not null)
                                        {

                                                  var response = new StreamSDKResponse { };
                                                  var data = new MeetingMemberLeftResponse { LeaveReason = MeetingLeaveReason.DISCONNECT, MeetingId = participant.MeetingId, MemberUserId = participant.UserId, MemberUserName = participant.UserName };
                                                  response.Data = data;
                                                  response.Status = true;
                                                  await Groups.RemoveFromGroupAsync(Context.ConnectionId, participant.MeetingId);
                                                  AppLog.Log("Sent user left meeting on disconnect");
                                                  await Clients.Group(participant.MeetingId).SendAsync(ClientHubMethods.ReceiveUserLeft, response);
                                                  await MeetingsRepository.RemoveMeetingParticipant(participant.MeetingId, participant.Id);
                                                  await MeetingsRepository.RemoveParticipantSettings(participant.UserId, participant.MeetingId);
                                                  ConnectionService.RemoveSession(userSession.UserId, userSession.ParticipantId, userSession.MeetingId);
                                                  //   RecordSessionComplete(userSession.UserId);
                                                  //await MeetingsRepository.RemoveParticipantSettings(participant.Id);
                                        }
                              }
                    }

                    public async Task CompleteRecording(RecordingCompleteRequest request)
                    {

                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x => x.RecordingId == request.RecordingId);
                              if (session is not null)
                              {
                                        session.IsOnComplete = true;
                              }
                    }

                    /*public async override Task OnDisconnectedAsync(Exception? exception)
                    {
                              if (exception is not null)
                              {
                                        AppLog.Log($"A participant has disconnected from the hub : {exception.Message}");
                              }
                              else
                              {
                                        AppLog.Log($"A participant has disconnected from the hub ");
                              }
                              await base.OnDisconnectedAsync(exception);

                              var userSession = ConnectionService.GetSession(Context.ConnectionId, string.Empty);


                              AppLog.Log($"session left is null :{userSession is null} {JsonSerializer.Serialize(userSession)} {JsonSerializer.Serialize(ConnectionService.ConnectionCollection)}");

                              // 
                              if (userSession is not null)
                              {
                                        try
                                        {
                                                  await Groups.RemoveFromGroupAsync(Context.ConnectionId, userSession.UserId);
                                        }
                                        catch { }
                                        AppLog.Log($"{userSession.UserId} has disconnected because of  ");

                                        var participant = await MeetingsRepository.GetParticipant(userSession.UserId, userSession.MeetingId);
                                        *//*  var participants = await MeetingsRepository.GetUserMeetingParticipants(userSession.MeetingId);
                                          Parallel.ForEach(participants.ToList(), async partcipant =>
                                          {

                                          });*//*
                                        var user = await UserRepository.GetUserbyId(userSession.UserId);
                                        if (user is not null)
                                        {
                                                  if (user.Role == "anonymous-user")
                                                  {
                                                            await UserRepository.DeleteUser(user);
                                                  }
                                        }
                                        if (participant is not null)
                                        {

                                                  var response = new StreamSDKResponse { };
                                                  var data = new MeetingMemberLeftResponse { LeaveReason = MeetingLeaveReason.DISCONNECT, MeetingId = participant.MeetingId, MemberUserId = participant.UserId, MemberUserName = participant.UserName };
                                                  response.Data = data;
                                                  response.Status = true;
                                                  await Groups.RemoveFromGroupAsync(Context.ConnectionId, participant.MeetingId);
                                                  AppLog.Log("Sent user left meeting on disconnect");
                                                  await Clients.Group(participant.MeetingId).SendAsync(ClientHubMethods.ReceiveUserLeft, response);
                                                  await MeetingsRepository.RemoveMeetingParticipant(participant.MeetingId, participant.Id);
                                                  await MeetingsRepository.RemoveParticipantSettings(participant.UserId, participant.MeetingId);
                                                  ConnectionService.RemoveSession(userSession.UserId, userSession.ParticipantId, userSession.MeetingId);
                                                  //  RecordSessionComplete(userSession.UserId);
                                                  //await MeetingsRepository.RemoveParticipantSettings(participant.Id);
                                        }
                              }
                    }*/

                    protected void RecordSessionComplete(string userid)
                    {
                              if (RecordSingleton.RecordingSession.Where(x => x.UserId == userid).Any())
                              {
                                        var recordSession = RecordSingleton.RecordingSession.Where(x => x.UserId == userid).FirstOrDefault();
                                        if (recordSession is not null)
                                        {
                                                  AppLog.Log($"Setting recording session by user {recordSession.UserId} of meeting id {recordSession.MeetingId} to COMPLETE.");
                                                  recordSession.IsOnComplete = true;
                                        }
                              }
                    }

                    public async Task MeetingMemberStreamUpdate(MemberStreamUpdateRequest request)
                    {

                              await Clients.Group(request.MeetingId).SendAsync(ClientHubMethods.ReceiveStreamUpdate, new MemberStreamUpdateResponse { Audio = request.Audio, Video = request.Video, MeetingId = request.MeetingId, UserId = request.UserId });
                    }

                    public async Task MeetingMemberPresent(MemberPresentRequest request)
                    {
                              var session = ConnectionService.GetSession(request.UserId, meetingid: request.MeetingId);
                              if (session is not null)
                              {
                                        session.IsPresenting = request.Toggle;
                              }
                              await Clients.Group(request.MeetingId).SendAsync(ClientHubMethods.ReceiveMemberPresent, new MemberPresentResponse { Width = request.Width, Height = request.Height, Toggle = request.Toggle, MeetingId = request.MeetingId, UserId = request.UserId });

                    }

                    public async Task ReconnectParticipant(ReconnectMemberRequest request)
                    {
                              var session = ConnectionService.GetSession(userId: request.UserId, meetingid: request.MeetingId);
                              if (session is not null)
                              {
                                        await Clients.Client(session.ConnectionId).SendAsync(ClientHubMethods.ReceiveReconnect, new MemberReconnectResponse { MeetingId = request.MeetingId, UserId = request.PeerId, Settings = request.Settings });
                              }
                              // await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientHubMethods.ReceiveRenegotiation, new MemberRenegotiationResponse { UserId = request.UserId, Settings = request.Settings });
                    }

                    public async Task RenegotiateParticipant(MemberRenegotiateRequest request)
                    {
                              AppLog.Log($"Renegotiation requested by user {request.UserId}");

                              await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientHubMethods.ReceiveRenegotiation, new MemberRenegotiationResponse { UserId = request.UserId, Settings = request.Settings });
                    }

                    public async Task UserHasAllPeersConnected(AllPeersConnectedRequest request)
                    {
                              var session = ConnectionService.GetSession(userId: request.UserId, meetingid: request.MeetingId);
                              if (session is not null)
                              {
                                        await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientHubMethods.AllPeersConnected, new AllPeersConnectedResponse { UserId = session.UserId, ConnectionState = request.ConnectionState });
                              }
                    }

                    /// <summary>
                    /// Request made by user to reconnect to meeting
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    /// <exception cref="Exception"></exception>
                    public async Task ParticipantReconnect(MeetingReconnectRequest request)
                    {
                              var userId = request.UserId;
                              AppLog.Log($"user of id {request.UserId} has connection id {Context.ConnectionId} after reconnection \n {JsonSerializer.Serialize(ConnectionService.ConnectionCollection)}");
                              var meeting_cache_key = $"meeting:{request.MeetingId}";

                              if (MemoryCache.TryGetValue(meeting_cache_key, out IMeeting meeting) == false)
                              {
                                        meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              }
                              if (meeting is null)
                              {
                                        return;
                                        //throw new Exception("Meeting Not found!");
                              }

                              var meeting_settings_cachekey = $"settings:{request.MeetingId}";

                              if (MemoryCache.TryGetValue(meeting_settings_cachekey, out IMeetingSettings? meetingSettings) == false)
                              {
                                        meetingSettings = await MeetingsRepository.GetMeetingSettings(request.MeetingId);
                                        MemoryCache.Set(meeting_settings_cachekey, meetingSettings, TimeSpan.FromHours(2));

                              }
                              var meetingParticipants = await MeetingsRepository.GetUserMeetingParticipants(request.MeetingId);
                              IMeetingParticipant? participant = meetingParticipants.Where(x => x.UserId == userId).FirstOrDefault();
                              if (participant is null)
                              {
                                        var user = await UserRepository.GetUserbyId(userId);
                                        if (user is null)
                                        {
                                                  AppLog.Log($"Creating a new user because user of id {userId} does not exist");
                                                  user = new UserEntity { Email = string.Empty, UserName = string.Join(string.Empty, Guid.NewGuid().ToString().Replace("-", "").Take(6).ToList()), Id = Guid.NewGuid().ToString(), TimeStamp = DateTime.UtcNow };
                                                  userId = user.Id;
                                        }
                                        participant = new MeetingParticipantEntity
                                        {
                                                  Camera = false,
                                                  Id = Guid.NewGuid().ToString(),
                                                  JoinTimeStamp = DateTime.UtcNow,
                                                  MeetingId = request.MeetingId,
                                                  UserId = userId,
                                                  Mic = true,
                                                  Screen = false,
                                                  UserName = user is null ? string.Empty : user.UserName,
                                                  Email = user is null ? string.Empty : user.Email
                                        };
                                        await MeetingsRepository.AddMeetingParticipant(participant);
                                        //AppLog.Log($"Added meeting participant  {user.Id} / {user.UserName} as meeting participant");
                                        meetingParticipants.Add(participant);
                              }
                              else
                              {
                                        return;
                                        //throw new Exception();
                              }
                              ConnectionService.AddSession(userId, Context.ConnectionId, request.UserName, participant.Id, request.MeetingId);
                              //AppLog.Log(JsonSerializer.Serialize(ConnectionService.ConnectionCollection));

                              /*    await Parallel.ForEachAsync(meetingParticipants.ToList(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (member, ct) =>
        {
                  if (!ConnectionService.HasSession(member.UserId, member.Id))
                  {
                            // Find the target safely
                            var target = meetingParticipants.FirstOrDefault(x => x.UserId == member.UserId);
                            if (target is not null)
                            {
                                      AppLog.Log($"Eliminating participant {JsonSerializer.Serialize(target)} because not in connection list");

                                      // Thread-safe removal from shared collection
                                      lock (meetingParticipants)
                                      {
                                                meetingParticipants.Remove(target);
                                      }

                                      await MeetingsRepository.RemoveMeetingParticipant(request.MeetingId, target.Id);
                            }
                  }
        });
    */
                              var participantSettings = await MeetingsRepository.GetParticipantSettings(userId, request.MeetingId);
                              if (participantSettings is null)
                              {
                                        participantSettings = new ParticipantSettings
                                        {
                                                  Id = Guid.NewGuid().ToString(),
                                                  AudioEnabled = request.MemberSettings.AudioEnabled,
                                                  MeetingId = request.MeetingId,
                                                  ScreenAudioEnabled = request.MemberSettings.ScreenVideoEnabled,
                                                  ScreenVideoEnabled = request.MemberSettings.ScreenVideoEnabled,
                                                  UserId = userId,
                                                  VideoEnabled = request.MemberSettings.VideoEnabled
                                        };
                                        await MeetingsRepository.AddParticpantSettings(participantSettings);
                              }
                              MeetingSettings MeetSettings = null;
                              if (meetingSettings is not null)
                              {
                                        MeetSettings = new MeetingSettings
                                        {
                                                  AudioEnabled = meetingSettings.AudioEnabled,
                                                  MeetingId = meetingSettings.MeetingId,
                                                  Id = meetingSettings.Id,
                                                  MeetingChatMode = meetingSettings.MeetingChatMode,
                                                  HandRaisingEnabled = meetingSettings.HandRaisingEnabled,
                                                  RecordEnabled = meetingSettings.RecordEnabled,
                                                  JoiningCriteria = meetingSettings.JoiningCriteria,
                                                  ScreenEnabled = meetingSettings.ScreenEnabled,
                                                  VideoEnabled = meetingSettings.VideoEnabled
                                        };
                              }
                              var chatRoom = await MeetingsRepository.GetMeetingChatRoom(meeting.Id);
                              var messages = await MeetingsRepository.GetMeetingChat(chatRoom.Id);

                              var data = new MeetingResponse
                              {
                                        UserDefaultId = userId,
                                        Meeting = new MeetingEntity
                                        {
                                                  ChatRoomId = chatRoom.Id,
                                                  Description = meeting.Description,
                                                  Duration = meeting.Duration,
                                                  EndTime = meeting.EndTime,
                                                  HostId = meeting.HostId,
                                                  Id = meeting.Id,
                                                  NumParticipants = meeting.NumParticipants,
                                                  PassCode = meeting.PassCode,
                                                  ShareUrl = meeting.ShareUrl,
                                                  StartTime = meeting.StartTime,
                                                  Title = meeting.Title,
                                        },
                                        MeetingSettings = MeetSettings,
                                        ParticipantSettings = new ParticipantSettings
                                        {
                                                  Id = participantSettings.Id,
                                                  MeetingId = participantSettings.Id,
                                                  AudioEnabled = participantSettings.AudioEnabled,
                                                  VideoEnabled = participantSettings.VideoEnabled,
                                                  UserId = userId,
                                                  ScreenVideoEnabled = participantSettings.ScreenVideoEnabled,
                                                  ScreenAudioEnabled = participantSettings.ScreenAudioEnabled,

                                        },
                                        Participants = meetingParticipants.Select(x => new MeetingSessionParticipant
                                        {
                                                  MeetingId = x.MeetingId,
                                                  Camera = x.Camera,
                                                  Id = x.Id,
                                                  Email = x.Email,
                                                  JoinTimeStamp = x.JoinTimeStamp,
                                                  Mic = x.Mic,
                                                  Screen = x.Screen,
                                                  UserId = x.UserId,
                                                  UserName = x.UserName,
                                        }).ToList(),
                                        ChatMessages = messages.Select(x => new ChatMessageEntity
                                        {
                                                  Id = x.Id,
                                                  ChatRoomId = x.ChatRoomId,
                                                  IsHtmlMessage = x.IsHtmlMessage,
                                                  Message = x.Message,
                                                  SenderId = x.SenderId,
                                                  SenderName = x.SenderName,
                                                  TimeStamp = x.TimeStamp
                                        }).ToList(),
                                        ChatRoom = new ChatRoomEntity { Id = chatRoom.Id, MeetingId = chatRoom.MeetingId }
                              };

                              var response = new StreamSDKResponse { Data = data, Status = true, Message = "Success Joining Meeting" };
                              AppLog.Log($"User of id {userId} has joined the meeting of title {meeting.Title} and id {meeting.Id} "); //response: {JsonSerializer.Serialize(response)}");

                              await Clients.Client(Context.ConnectionId).SendAsync(ClientHubMethods.MeetingJoinSuccess, response);
                              var userJoinedResponse = new MeetingMemeberJoinedResponse()
                              {
                                        UserId = userId,
                                        UserName = request.UserName,
                                        MeetingId = meeting.Id,
                                        MemberSettings = new ParticipantSettings
                                        {
                                                  Id = participantSettings.Id,
                                                  AudioEnabled = participantSettings.AudioEnabled,
                                                  MeetingId = meeting.Id,
                                                  ScreenAudioEnabled = participantSettings.ScreenAudioEnabled,
                                                  ScreenVideoEnabled = participantSettings.ScreenVideoEnabled,
                                                  UserId = userId,
                                                  VideoEnabled = participantSettings.VideoEnabled

                                        }
                              };
                              AppLog.Log($"Sent member joined response : {JsonSerializer.Serialize(userJoinedResponse)} to user");

                              await Groups.AddToGroupAsync(Context.ConnectionId, meeting.Id);
                              await Clients.GroupExcept(meeting.Id, new List<string> { Context.ConnectionId }).SendAsync(
                                                            ClientHubMethods.ReceiveUserJoined,
                                                            new StreamSDKResponse()
                                                            {
                                                                      Data = userJoinedResponse,
                                                                      Message = "User joined",
                                                                      Status = true
                                                            });
                              MemoryCache.Set(meeting_cache_key, meeting, TimeSpan.FromHours(2));
                    }

                    public async Task MeetingJoin(MeetingJoinRequest request)
                    {
                              //AppLog.Log("MeetingJoin is the function");
                              //AppLog.Log($"Content : {JsonSerializer.Serialize(request)} {request.UserId} {request.UserId == string.Empty}");
                              var meeting_cache_key = $"meeting:{request.MeetingId}";
                              var participants_cache_key = $"user:{request.MeetingId}";
                              //await RemoveUserSession(request.UserId);

                              var userId = request.UserId == string.Empty ? Guid.NewGuid().ToString() : request.UserId;


                              IMeeting meeting;
                              if (MemoryCache.TryGetValue(meeting_cache_key, out meeting) == false)
                              {
                                        meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              }

                              var userName = request.UserName;
                              var meetingSettings = await MeetingsRepository.GetMeetingSettings(request.MeetingId);

                              /*       if (MemoryCache.TryGetValue(participants_cache_key, out List<IMeetingParticipant> meetingParticipants) == false)
                                     {

                                     }*/
                              /*
                               * Get the user participant
                               */
                              List<IMeetingParticipant> meetingParticipants = await MeetingsRepository.GetUserMeetingParticipants(request.MeetingId);
                              IMeetingParticipant? participant = meetingParticipants.Where(x => x.UserId == userId).FirstOrDefault();
                              await Parallel.ForEachAsync(meetingParticipants.Select(x => new Tuple<string, string>(x.Id, x.UserId)).ToList(), CancellationToken.None, async (participantInfo, _) =>
                              {
                                        if (ConnectionService.HasSession(participantInfo.Item2, participantInfo.Item1) == false)
                                        {
                                                  var target = meetingParticipants.Where(x => x.UserId == x.Id).FirstOrDefault();
                                                  AppLog.Log(JsonSerializer.Serialize(ConnectionService.ConnectionCollection));
                                                  if (target is not null)
                                                  {
                                                            AppLog.Log($"Eliminating participant {JsonSerializer.Serialize(target)} because not in connection list");
                                                            meetingParticipants.Remove(target);
                                                            ConnectionService.RemoveSession(participantInfo.Item2, participantInfo.Item1, meeting.Id);
                                                            await MeetingsRepository.RemoveMeetingParticipant(request.MeetingId, target.Id);
                                                  }
                                        }
                              });
                              if (participant is null)
                              {
                                        var user = await UserRepository.GetUserbyId(userId);
                                        if (user is null)
                                        {
                                                  AppLog.Log($"Creating a new user because user of id {userId} does not exist");
                                                  user = new UserEntity { Email = string.Empty, UserName = string.Join(string.Empty, Guid.NewGuid().ToString().Replace("-", "").Take(6).ToList()), Id = Guid.NewGuid().ToString(), TimeStamp = DateTime.UtcNow };
                                                  userId = user.Id;
                                                  userName = user.UserName;
                                        }
                                        participant = new MeetingParticipantEntity
                                        {
                                                  Camera = false,
                                                  Id = Guid.NewGuid().ToString(),
                                                  JoinTimeStamp = DateTime.UtcNow,
                                                  MeetingId = request.MeetingId,
                                                  UserId = userId,
                                                  Mic = true,
                                                  Screen = false,
                                                  UserName = user is null ? string.Empty : user.UserName,
                                                  Email = user is null ? string.Empty : user.Email
                                        };
                                        await MeetingsRepository.AddMeetingParticipant(participant);
                                        AppLog.Log($"Added meeting participant  {user.Id} / {user.UserName} as meeting participant");
                                        meetingParticipants.Add(participant);
                              }

                              var participantSettings = await MeetingsRepository.GetParticipantSettings(userId, request.MeetingId);

                              if (participantSettings is null)
                              {
                                        participantSettings = new ParticipantSettings
                                        {
                                                  Id = Guid.NewGuid().ToString(),
                                                  AudioEnabled = request.MemberSettings.AudioEnabled,
                                                  MeetingId = request.MeetingId,
                                                  ScreenAudioEnabled = request.MemberSettings.ScreenVideoEnabled,
                                                  ScreenVideoEnabled = request.MemberSettings.ScreenVideoEnabled,
                                                  UserId = userId,
                                                  VideoEnabled = request.MemberSettings.VideoEnabled
                                        };
                                        await MeetingsRepository.AddParticpantSettings(participantSettings);
                              }
                              MeetingSettings MeetSettings = null;
                              if (meetingSettings is not null)
                              {
                                        MeetSettings = new MeetingSettings
                                        {
                                                  AudioEnabled = meetingSettings.AudioEnabled,
                                                  MeetingId = meetingSettings.MeetingId,
                                                  Id = meetingSettings.Id,
                                                  MeetingChatMode = meetingSettings.MeetingChatMode,
                                                  HandRaisingEnabled = meetingSettings.HandRaisingEnabled,
                                                  RecordEnabled = meetingSettings.RecordEnabled,
                                                  JoiningCriteria = meetingSettings.JoiningCriteria,
                                                  ScreenEnabled = meetingSettings.ScreenEnabled,
                                                  VideoEnabled = meetingSettings.VideoEnabled
                                        };
                              }
                              var chat_room_cachekey = $"chatroom:{meeting.Id}";
                              if (MemoryCache.TryGetValue(chat_room_cachekey, out IChatRoom? chatRoom) == false)
                              {
                                        chatRoom = await MeetingsRepository.GetMeetingChatRoom(meeting.Id);
                                        MemoryCache.Set(chat_room_cachekey, chatRoom, TimeSpan.FromHours(2));
                              }
                              var messages = await MeetingsRepository.GetMeetingChat(chatRoom.Id);
                              var data = new MeetingResponse
                              {
                                        UserDefaultId = userId,
                                        Meeting = new MeetingEntity
                                        {
                                                  ChatRoomId = chatRoom.Id,
                                                  Description = meeting.Description,
                                                  Duration = meeting.Duration,
                                                  EndTime = meeting.EndTime,
                                                  HostId = meeting.HostId,
                                                  Id = meeting.Id,
                                                  NumParticipants = meeting.NumParticipants,
                                                  PassCode = meeting.PassCode,
                                                  ShareUrl = meeting.ShareUrl,
                                                  StartTime = meeting.StartTime,
                                                  Title = meeting.Title,
                                                  IsHostFirstProtocol = meeting.IsHostFirstProtocol,
                                                  TimeStamp = meeting.TimeStamp
                                        },
                                        MeetingSettings = MeetSettings,
                                        ParticipantSettings = new ParticipantSettings
                                        {
                                                  Id = participantSettings.Id,
                                                  MeetingId = participantSettings.Id,
                                                  AudioEnabled = participantSettings.AudioEnabled,
                                                  VideoEnabled = participantSettings.VideoEnabled,
                                                  UserId = userId,
                                                  ScreenVideoEnabled = participantSettings.ScreenVideoEnabled,
                                                  ScreenAudioEnabled = participantSettings.ScreenAudioEnabled,

                                        },
                                        Participants = meetingParticipants.Select(x => new MeetingSessionParticipant
                                        {
                                                  MeetingId = x.MeetingId,
                                                  Camera = x.Camera,
                                                  Id = x.Id,
                                                  Email = x.Email,
                                                  JoinTimeStamp = x.JoinTimeStamp,
                                                  Mic = x.Mic,
                                                  Screen = x.Screen,
                                                  UserId = x.UserId,
                                                  UserName = x.UserName,
                                        }).ToList(),
                                        ChatMessages = messages.Select(x => new ChatMessageEntity
                                        {
                                                  Id = x.Id,
                                                  ChatRoomId = x.ChatRoomId,
                                                  IsHtmlMessage = x.IsHtmlMessage,
                                                  Message = x.Message,
                                                  SenderId = x.SenderId,
                                                  SenderName = x.SenderName,
                                                  TimeStamp = x.TimeStamp
                                        }).ToList(),
                                        ChatRoom = new ChatRoomEntity { Id = chatRoom.Id, MeetingId = chatRoom.MeetingId }
                              };
                              var response = new StreamSDKResponse { Data = data, Status = true, Message = "Success Joining Meeting" };
                              //AppLog.Log($"User of id {userId} has joined the meeting of title {meeting.Title} and id {meeting.Id} "); //response: {JsonSerializer.Serialize(response)}");

                              RecordSessionComplete(userId);

                              ConnectionService.AddSession(userId, Context.ConnectionId, request.UserName, participant.Id, request.MeetingId);

                              await Clients.Caller.SendAsync(ClientHubMethods.MeetingJoinSuccess, response);
                              var userJoinedResponse = new MeetingMemeberJoinedResponse() { UserId = userId, UserName = userName, MeetingId = meeting.Id, MemberSettings = request.MemberSettings };
                              //AppLog.Log($"Sent member joined response : {JsonSerializer.Serialize(userJoinedResponse)} to user");
                              await Groups.AddToGroupAsync(Context.ConnectionId, meeting.Id);
                              await Clients.GroupExcept(meeting.Id, new List<string> { Context.ConnectionId }).SendAsync(
                                                            ClientHubMethods.ReceiveUserJoined,
                                                            new StreamSDKResponse()
                                                            {
                                                                      Data = userJoinedResponse,
                                                                      Message = "User joined",
                                                                      Status = true
                                                            });
                              var session = ConnectionService.ConnectionCollection.Where(x => x.IsPresenting && x.MeetingId == request.MeetingId).FirstOrDefault();
                              if (session is not null)
                              {
                                        //await Task.Delay(4000);
                                        await Clients.Caller.SendAsync(ClientHubMethods.ReceiveMemberPresent, new MemberPresentResponse { Width = 0, Height = 0, Toggle = true, MeetingId = request.MeetingId, UserId = session.UserId });
                              }
                              Console.WriteLine(JsonSerializer.Serialize(data.Participants));
                              Console.WriteLine(data.Participants.Count);
                              MemoryCache.Set(participants_cache_key, meetingParticipants, TimeSpan.FromHours(2));
                              MemoryCache.Set(meeting_cache_key, meeting, TimeSpan.FromHours(2));
                    }

                    public async Task MeetingLeave(MeetingLeaveRequest request)
                    {
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              try
                              {
                                        await Groups.RemoveFromGroupAsync(Context.ConnectionId, request.MeetingId);

                              }
                              catch
                              { }
                              if (user is not null)
                              {
                                        if (user.Role == "anonymous-user")
                                        {
                                                  // AppLog.Log("An anonymous user has left the meeting");
                                                  await UserRepository.DeleteUser(user);
                                        }
                              }

                              var participant = await MeetingsRepository.GetParticipant(request.UserId, request.MeetingId);

                              if (participant is not null)
                              {
                                        await Clients.Group(request.MeetingId).SendAsync(ClientHubMethods.ReceiveUserLeft, new StreamSDKResponse
                                        {
                                                  Data = new MeetingMemberLeftResponse
                                                  {
                                                            MeetingId = request.MeetingId,
                                                            MemberUserId = request.UserId,
                                                            MemberUserName = request.UserName,
                                                            LeaveReason = MeetingLeaveReason.USER
                                                  },
                                                  Message = "User has left the meeting.",
                                                  Status = true
                                        });
                                        await MeetingsRepository.RemoveMeetingParticipant(request.MeetingId, participant.Id);
                                        await MeetingsRepository.RemoveParticipantSettings(participant.UserId, participant.MeetingId);


                              }
                              ConnectionService.RemoveSession(userId: request.UserId, meetingid: request.MeetingId);
                              RecordSessionComplete(request.UserId);
                    }

                    public async Task MessageHost(MessageHostRequest request)
                    {
                              Console.WriteLine($"Received host message {JsonSerializer.Serialize(request)}");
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

                              var message = new StreamSDKResponse
                              {
                                        Data = new SendMessageResponse
                                        {
                                                  Id = messageSchema.Id,
                                                  ChatRoomId = request.ChatRoomId,
                                                  Message = request.Message,
                                                  SenderId = request.SenderId,
                                                  SenderUserName = request.SenderUserName,
                                                  TimeStamp = request.Timestamp,

                                        },
                                        Status = true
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
                              Console.WriteLine(JsonSerializer.Serialize(request));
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

                              await Clients.Group(request.ChatRoomId).SendAsync(ClientHubMethods.ReceiveMeetingMessage, new StreamSDKResponse
                              {
                                        Data = new SendMessageResponse
                                        {
                                                  Id = messageSchema.Id,
                                                  ChatRoomId = request.ChatRoomId,
                                                  Message = request.Message,
                                                  SenderId = request.SenderId,
                                                  SenderUserName = request.SenderUserName,
                                                  TimeStamp = request.Timestamp,
                                        },
                                        Status = true
                              });
                              await MeetingsRepository.AddChatMessage(messageSchema);
                    }
          }

}
