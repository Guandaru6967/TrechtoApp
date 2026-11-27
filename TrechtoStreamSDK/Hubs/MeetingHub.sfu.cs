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
using System.Collections.Concurrent;
using System.Text.Json;
using System.Xml.Linq;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Models;

namespace TrechtoStreamSDK.Hubs
{
          public partial  class MeetingHub
          {
                    // Producer registration is a request/response handshake across two SignalR
                    // connections (browser -> hub -> SFU -> hub -> browser). Keep the pending
                    // result in a process-wide dictionary because SignalR creates Hub instances
                    // per connection/invocation.
                    private static readonly ConcurrentDictionary<string, TaskCompletionSource<string>> PendingProducerRegistrations = new(StringComparer.Ordinal);

                    private static void CompleteProducerRegistration(string? requestId, string? producerId, Exception? error = null)
                    {
                              if (string.IsNullOrWhiteSpace(requestId)) return;
                              if (PendingProducerRegistrations.TryGetValue(requestId, out var completion))
                              {
                                        if (error is not null) completion.TrySetException(error);
                                        else if (!string.IsNullOrWhiteSpace(producerId)) completion.TrySetResult(producerId);
                              }
                    }
                    public async override Task OnDisconnectedAsync(Exception? exception) 
                    {
                              AppLog.Log($"User context.id : {Context.ConnectionId}");
                              if (exception is not null)
                              {
                                        AppLog.Log($"Exception {exception!.Message} {exception is null} {exception!.HResult}");
                              }
                              // Recording uploads use a dedicated SignalR connection which may not
                              // be represented in ConnectionService.ConnectionCollection. Finalize by
                              // the exact connection recorded when the upload session was initiated.
                              // This path also covers hard refreshes/closed tabs where pagehide cannot
                              // complete a client-side stop handshake.
                              var disconnectedRecordingSessions = RecordSingleton.RecordingSession
                                        .Where(x => string.Equals(x.UserConnectionId, Context.ConnectionId, StringComparison.Ordinal) && !x.IsOnComplete)
                                        .ToList();
                              foreach (var recordingSession in disconnectedRecordingSessions)
                              {
                                        recordingSession.RecorderActive = false;
                                        AppLog.Log($"[REC] Recorder connection {Context.ConnectionId} closed for recording {recordingSession.RecordingId}; scheduling asynchronous finalization.");
                                        RecordSingleton.ScheduleFinalizeAfterDisconnect(
                                                  recordingSession.UserId,
                                                  recordingSession.MeetingId,
                                                  connectionId: Context.ConnectionId);
                              }

                              var disconnectedSessions = ConnectionService.ConnectionCollection
                                        .Where(x => x.ConnectionId == Context.ConnectionId)
                                        .ToList();
                              foreach (var connection in disconnectedSessions)
                              {
                                        if (!ConnectionService.RemoveSession(connection.UserId, connection.ParticipantId, connection.MeetingId, Context.ConnectionId))
                                        {
                                                  continue;
                                        }
                                        if (ConnectionService.GetParticipantSession(connection.ParticipantId, connection.MeetingId) is not null)
                                        {
                                                  AppLog.Log($"Skipped disconnect cleanup for {connection.ParticipantId}; a newer session is active in meeting {connection.MeetingId}.");
                                                  continue;
                                        }
                                        if (!string.IsNullOrWhiteSpace(connection.MeetingId))
                                        {
                                                  try
                                                  {
                                                            var disconnectedMeeting = await MeetingsRepository.GetMeeting(connection.MeetingId);
                                                            var disconnectedUserIsHost = disconnectedMeeting is not null &&
                                                                      (string.Equals(connection.UserId, disconnectedMeeting.HostId, StringComparison.Ordinal) ||
                                                                       string.Equals(connection.ParticipantId, disconnectedMeeting.HostId, StringComparison.Ordinal) ||
                                                                       string.Equals(connection.Id, disconnectedMeeting.HostId, StringComparison.Ordinal));
                                                            var id = connection.UserName.Replace("USR-", "");
                                                            if (ConnectionService.UidNames[connection.MeetingId].Contains(id))
                                                            {
                                                                      ConnectionService.UidNames[connection.MeetingId].Remove(id);
                                                            }
                                                            if (disconnectedMeeting?.IsHostFirstProtocol == true && disconnectedUserIsHost)
                                                            {
                                                                      // Waiting-room connections and already-admitted connections belong to
                                                                      // different SignalR groups. Notify both so host absence always gates media UI.
                                                                      await Clients.Group($"host-first-waiting:{connection.MeetingId}").SendAsync("HostFirstHostUnavailable");
                                                                      await Clients.Group(connection.MeetingId).SendAsync("HostFirstHostUnavailable");
                                                            }
                                                  }
                                                  catch (Exception notifyError)
                                                  {
                                                            AppLog.Log($"Could not update host-first lobby after disconnect: {notifyError.Message}");
                                                  }
                                        }
                                        AppLog.Log($"User disconnected : {connection.UserId} {connection.ConnectionId} in meeting {connection.MeetingId}");
                                        await Clients.Group("server").SendAsync("CleanParticipant", new { ParticipantId = connection.ParticipantId, MeetingId = connection.MeetingId });
                                        if (ConnectionService.GetParticipantSession(connection.ParticipantId, connection.MeetingId) is null &&
                                                  !string.IsNullOrWhiteSpace(connection.MeetingId))
                                        {
                                                  await Clients.GroupExcept(connection.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveParticipantLeft, new MemberLeftResponse { Reason = MeetingLeaveReason.DISCONNECT, ParticipantId = connection.ParticipantId });
                                        }
                              }
                              if (disconnectedSessions.Count == 0)
                              {
                                        AppLog.Log("Connection not found so meeting members not notified");
                              }
                    }
                    public async Task NotifyServerProducerStopped(ProducerStoppedRequest request) 
                    {

                              var session = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.ParticipantId == request.ParticipantId &&
                                        x.MeetingId == request.MeetingId &&
                                        x.ConnectionId == Context.ConnectionId);
                              if (session is not null)
                              {
                                        if (session.ProducerTracks.VideoProducerId == request.ProducerId)
                                        {
                                                  session.ProducerTracks.VideoProducerId = string.Empty;
                                        }
                                        if (session.ProducerTracks.AudioProducerId == request.ProducerId)
                                        {
                                                  session.ProducerTracks.AudioProducerId = string.Empty;
                                        }
                                        if (session.ProducerTracks.SecondaryAudioProducerId == request.ProducerId)
                                        {
                                                  session.ProducerTracks.SecondaryAudioProducerId = string.Empty;
                                        }
                                        AppLog.Log($"Producer stopped for participant {request.ParticipantId}.");
                                        //await Clients.Caller.SendAsync(ClientMethods.ReceiveProducerClosed, new ProducerClosedResponse { ProducerId = request.ProducerId, ParticipantId = request.ParticipantId });
                                        await Clients.GroupExcept(session.MeetingId, new List<string> { session.ConnectionId }).SendAsync(ClientMethods.ReceiveProducerUnavailable, new ProducerUnavailableResponse { ProducerId = request.ProducerId, ParticipantId = request.ParticipantId });
                                        await Clients.Group("server").SendAsync("ProducerClosed", new { MeetingId = request.MeetingId, ProducerId = request.ProducerId, ParticipantId = request.ParticipantId });
                              }
                    }
                    public async Task UserProducerClosed(ProducerStoppedRequest request) 
                    {
                              await Clients.Caller.SendAsync(ClientMethods.ReceiveUserProducerClosed, new ProducerClosedResponse { ProducerId = request.ProducerId, ParticipantId = request.ParticipantId });
                    }
                    public async Task ConsumerCreationFailed(ConsumerFailedRequest request)
                    {
                              var session = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.ParticipantId == request.ParticipantId && x.MeetingId == request.MeetingId);
                              if (session is null)
                              {
                                        AppLog.Log($"Consumer failure reported for inactive receiver {request.ParticipantId} in meeting {request.MeetingId}.");
                                        return;
                              }

                              AppLog.Log($"Consuming producer {request.ProducerId} failed for receiver {request.ParticipantId}; owner={request.MemberId}, kind={request.Kind}.");
                              await Clients.Client(session.ConnectionId).SendAsync(ClientMethods.ReceiveConsumerFailed,
                                        new ConsumerFailedResponse
                                        {
                                                  MemberId = request.MemberId,
                                                  Kind = request.Kind,
                                                  ProducerId = request.ProducerId
                                        });
                    }
                    public async Task RestoreUserMeetingSession(SessionRestoreRequest request) 
                    {
                              AppLog.Log($"Restoring participant of id  {request.ParticipantId}  and username  {request.UserName} , of meeting {request.MeetingId}. ");
                              var name = request.UserName;
                              var user = await UserRepository.GetUserbyId(request.ParticipantId);
                              var id = request.ParticipantId;

                              var displayName = user is null ? "USR-" + request.ParticipantId : user.UserName;/* EnsureUniqueMeetingDisplayName(
                                        request.MeetingId,
                                        request.ParticipantId,
                                        user is null ? "USR-" + request.ParticipantId : user.UserName);*/
                              var participantSession = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participantSession is null)
                              {
                                        AppLog.Log("User session  of id {0} does not exsists creating  session", request.ParticipantId);
                                        participantSession = new ParticipantSession
                                        {
                                                  Id = id,
                                                  ParticipantId = id,
                                                  UserName = displayName,
                                                  Email = user is null ? request.Email : user.Email,
                                                  UserId = id,
                                                  // restore media state from client request so transient reconnects don't force re-capture
                                                  IsPresenting = request.IsPresenting,
                                                  MeetingId = request.MeetingId,
                                                  ConnectionId = Context.ConnectionId,
                                                  JoinTimeStamp = DateTimeOffset.Now,
                                                  VideoEnabled = request.CameraEnabled,
                                                  AudioEnabled = request.MicrophoneEnabled,
                                                  IsWaitingRoom = false,
                                        };
                              }
                              else
                              {
                                        AppLog.Log("User session  of id {0} already exsists .", request.ParticipantId);
                                        participantSession.ConnectionId = Context.ConnectionId;
                                        participantSession.UserName = displayName;
                                        participantSession.Email = user is null ? request.Email : user.Email;
                                        participantSession.UserId = id;
                                        participantSession.MeetingId = request.MeetingId;
                                        participantSession.JoinTimeStamp = DateTimeOffset.Now;
                                        // Respect client-provided capture settings rather than forcing defaults on reconnect
                                        participantSession.VideoEnabled = request.CameraEnabled;
                                        participantSession.AudioEnabled = request.MicrophoneEnabled;
                                        participantSession.IsPresenting = request.IsPresenting;
                                        participantSession.IsWaitingRoom = false;
                              }
                              ConnectionService.UpsertSession(participantSession);
                              // SignalR groups are connection-scoped and are not preserved when the
                              // automatic-reconnect connection ID changes. Restore the admitted member's
                              // meeting group before media publishing resumes.
                              await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"host-first-waiting:{request.MeetingId}");
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.MeetingId);
                              participantSession.ProducerTracks = new ParticipantProducerTracks
                              {
                                        ParticipantId = request.ParticipantId
                              };

                              MeetingParticipantEntity participant =  new MeetingParticipantEntity
                              { 
                                                  Camera = false,
                                                  Id = id,
                                                  JoinTimeStamp = DateTime.UtcNow,
                                                  MeetingId = request.MeetingId,
                                                  UserId = request.ParticipantId,
                                                  Mic = true,
                                                  Screen = false,
                                                  UserName = displayName,
                                                  Email = request.Email
                              };
                                     
                              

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
                              }
                              ).ToList();
                              if (meetingparticipants.Where(x => x.IsWaitingRoom == false).Count() < 1)
                              {
                                        meeting.StartTime = DateTimeOffset.UtcNow;
                                        await MeetingsRepository.UpdateMeeting(meeting);
                              }
                              var meetingSettings = await MeetingsRepository.GetMeetingSettings(request.MeetingId);

                              //var connection = ConnectionService.ConnectionCollection.Where(x => x.ParticipantId == request.ParticipantId && x.MeetingId==request.MeetingId).FirstOrDefault();
                              AppLog.Log($"Member joined meeting {participant.UserId} {participant.Email} {participant.UserName}");
                              await Clients.GroupExcept(meeting.Id, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveMemberJoined, new MemberJoinedResponse
                              {
                                        Participant = new MeetingParticipantEntity
                                        {
                                                  Id = participant.Id,
                                                  UserId = participant.UserId,
                                                  Email = participant.Email,
                                                  Camera = participantSession.VideoEnabled,
                                                  Mic = participantSession.AudioEnabled,
                                                  JoinTimeStamp = participantSession.JoinTimeStamp.UtcDateTime,
                                                  MeetingId = participantSession.MeetingId,
                                                  Screen = participantSession.IsPresenting,
                                                  UserName = participant.UserName,

                                        },
                              });
                              var members = ConnectionService.ConnectionCollection.Where(x => x.MeetingId == request.MeetingId && x.IsWaitingRoom == false).ToList();
                              var meetingMessages = await MeetingsRepository.GetMeetingChat(meeting.ChatRoomId);
                              if (meeting.IsHostFirstProtocol && participant.Id != meeting.HostId)
                              {
                                        await Clients.Caller.SendAsync(ClientMethods.ReceiveMeetingUpdate, new JoinMeetingResponse
                                        {

                                                  Participants = members.Select(x => new MeetingParticipantEntity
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
                                                  ChatMessages = meetingMessages.Select(x => new ChatMessageEntity
                                                  {
                                                            Id = x.Id,
                                                            ChatRoomId = x.ChatRoomId,
                                                            Message = x.Message,
                                                            SenderId = x.SenderId,
                                                            SenderName = x.SenderName,
                                                            TimeStamp = x.TimeStamp,
                                                            IsHtmlMessage = false,

                                                  }).ToList()


                                        });
                              }
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.MeetingId);
                              if (!string.IsNullOrWhiteSpace(meeting.ChatRoomId))
                              {
                                        await Groups.AddToGroupAsync(Context.ConnectionId, meeting.ChatRoomId);
                              }
                              if (participant.Id == meeting.HostId)
                              {
                                        await Groups.AddToGroupAsync(Context.ConnectionId, participant.Id);
                              }

                    }
                    public async Task MemberRestore(SessionRestoreRequest request) 
                    {
                              await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveMemberRestore,new SessionRestoreResponse { MemberId=request.ParticipantId});

                    }
                    public async Task ConnectMediaServer()
                    {
                              AppLog.Log("Sfu connected");
                              await Groups.AddToGroupAsync(Context.ConnectionId, "server");
                              //PATCH
                              //ConnectionService.MeetingSession.Clear();
                    }

                    public async Task LoadRouterRtpCapabilities(RouterRtpCapabilitiesRequest request) 
                    {
                              var meetingsession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                              if (meetingsession is null || string.IsNullOrWhiteSpace(request.RtpCapabilities))
                              {
                                        logger.LogWarning("Ignoring invalid router capabilities from the SFU. MeetingId={MeetingId}", request.MeetingId);
                                        return;
                              }

                              meetingsession.RouterRtpCapabilites = request.RtpCapabilities;
                              meetingsession.IsFetchingRtp = false;
                              AppLog.Log($"Router RTP capabilities loaded for meeting {request.MeetingId}.");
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
                              // Never forward DTLS parameters from a stale SignalR connection.
                              // During browser reconnects an old connection can briefly overlap the new one.
                              var participantSession = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participantSession is null || participantSession.ConnectionId != Context.ConnectionId)
                              {
                                        AppLog.Log($"Ignoring DTLS parameters from an inactive connection for participant {request.ParticipantId} in meeting {request.MeetingId}.");
                                        return;
                              }

                              await Clients.Group("server").SendAsync("ReceiveDTLSParameters", new
                              {
                                        MeetingId = request.MeetingId,
                                        ParticipantId = request.ParticipantId,
                                        DtlsParameters = request.DtlsParameters,
                                        IsReceiver = request.IsReceiver
                              });
                    }
                    public async Task RequestNewTransports(ParticipantTransportRequest request) 
                    {
                              var participantSession = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participantSession is null || participantSession.ConnectionId != Context.ConnectionId)
                              {
                                        AppLog.Log($"Ignoring transport reset from a non-active connection for participant {request.ParticipantId} in meeting {request.MeetingId}.");
                                        return;
                              }
                              AppLog.Log("Requesting new transports for user");
                              await Clients.Group("server").SendAsync("CleanParticipant", new BaseServerRequestParams { MeetingId = request.MeetingId, ParticipantId = request.ParticipantId });
                              request.IsReceiver = true;
                              await Clients.Group("server").SendAsync("CreateParticipantTransport", request);
                              request.IsReceiver = false;
                              await Clients.Group("server").SendAsync("CreateParticipantTransport",request);


                    }
                    public async Task CreateParticipantTransport(ParticipantTransportRequest request) 
                    {
                              var participantSession = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participantSession is null || participantSession.ConnectionId != Context.ConnectionId)
                              {
                                        AppLog.Log($"Ignoring transport creation from a non-active connection for participant {request.ParticipantId} in meeting {request.MeetingId}.");
                                        return;
                              }
                              AppLog.Log($"Creating participant transport for user {request.ParticipantId}");
                              await Clients.Group("server").SendAsync("CreateParticipantTransport", request);
                    }

                    public async Task ToggleParticipantStream(ParticipantToggleStreamRequest request) 
                    {
                              

                    }

                    public async Task CreateClientConsumerRtpParams(ServerCreateConsumerRequest request)
                    {
                              AppLog.Log($"Client consumer param requst by  {request.ParticipantId}"); 
                              await Clients.Group("server").SendAsync("CreateClientConsumerRtpParams", request);
                    }

                    public async Task ResumeConsumer(string meetingId, string participantId, string consumerId)
                    {
                              if (string.IsNullOrWhiteSpace(meetingId) ||
                                  string.IsNullOrWhiteSpace(participantId) ||
                                  string.IsNullOrWhiteSpace(consumerId))
                              {
                                        throw new HubException("Meeting, participant, and consumer IDs are required to resume media.");
                              }

                              var participantSession = ConnectionService.GetParticipantSession(participantId, meetingId);
                              if (participantSession is null || participantSession.ConnectionId != Context.ConnectionId)
                              {
                                        AppLog.Log($"Ignoring consumer resume from an inactive connection for participant {participantId} in meeting {meetingId}.");
                                        return;
                              }

                              await Clients.Group("server").SendAsync("ResumeConsumer", new
                              {
                                        MeetingId = meetingId,
                                        ParticipantId = participantId,
                                        ConsumerId = consumerId
                              });
                    }

                    public async Task<string> CreateClientProducerRtpParams(ServerCreateProducerRequest request)
                    {
                              var participantSession = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participantSession is null || participantSession.ConnectionId != Context.ConnectionId || participantSession.IsWaitingRoom)
                              {
                                        var message = $"Producer request rejected: participant {request.ParticipantId} is not active on this connection in meeting {request.MeetingId}.";
                                        AppLog.Log(message);
                                        throw new HubException(message);
                              }
                              if (string.IsNullOrWhiteSpace(request.RequestId))
                              {
                                        request.RequestId = Guid.NewGuid().ToString("N");
                              }

                              var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                              if (!PendingProducerRegistrations.TryAdd(request.RequestId, completion))
                              {
                                        throw new HubException($"Duplicate producer request ID {request.RequestId}.");
                              }

                              try
                              {
                                        AppLog.Log($"Client producer param request by {request.ParticipantId} for {request.Kind}, request={request.RequestId}.");
                                        await Clients.Group("server").SendAsync("CreateClientProducerRtpParams", request);
                                        var completed = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(12)));
                                        if (completed != completion.Task)
                                        {
                                                  throw new HubException($"SFU did not acknowledge producer request {request.RequestId} within 12 seconds.");
                                        }
                                        return await completion.Task;
                              }
                              finally
                              {
                                        PendingProducerRegistrations.TryRemove(request.RequestId, out _);
                              }
                    }

                    public async Task OnHostWaitingLobby(ParticipantWaitingRoomRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x => x.MeetingId == request.MeetingId && x.ParticipantId==request.ParticipantId);
                              if(participant is not null) 
                              {
                                        participant.IsWaitingRoom = false;
                                        participant.ProducerTracks = new ParticipantProducerTracks
                                        {
                                                  ParticipantId = request.ParticipantId
                                        };
                                        await Clients.Group("server").SendAsync("CleanParticipant", new BaseServerRequestParams { MeetingId = request.MeetingId, ParticipantId = request.ParticipantId });
                              }
                    }

                    public async Task ReceiveClientTransportParamaters(ClientSenderTransportRequest request) 
                    {
                              AppLog.Log($"Received Client transport params from sfu server for participant {request.Params.ParticipantId}");
                              var participantSession = ConnectionService.GetParticipantSession(request.Params.ParticipantId, request.Params.MeetingId);
                              if (participantSession is null)
                              {
                                        AppLog.Log($"Dropping transport parameters because participant {request.Params.ParticipantId} is no longer active in meeting {request.Params.MeetingId}.");
                                        return;
                              }

                              await Clients.Client(participantSession.ConnectionId).SendAsync(ClientMethods.TransportParameters,
                                        new ClientTransportParamsResponse
                                        {
                                                  IsReceiver = request.IsReceiver,
                                                  Params = request.Params
                                        });
                    } 

                    public async Task SetClientProducerAvailable(ParticipantProducerResultRequest request)
                    {
                              if (string.IsNullOrWhiteSpace(request.ProducerId) ||
                                        string.IsNullOrWhiteSpace(request.ParticipantId) ||
                                        string.IsNullOrWhiteSpace(request.MeetingId))
                              {
                                        throw new HubException("A producer ID, participant ID, and meeting ID are required.");
                              }

                              var participant = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participant is null || participant.IsWaitingRoom)
                              {
                                        var reason = $"Producer {request.ProducerId} rejected: participant {request.ParticipantId} is not admitted/active in meeting {request.MeetingId}.";
                                        AppLog.Log(reason);
                                        CompleteProducerRegistration(request.RequestId, null, new HubException(reason));
                                        return;
                              }
                              participant.ProducerTracks ??= new ParticipantProducerTracks
                              {
                                        ParticipantId = request.ParticipantId
                              };

                              if (request.IsAudio)
                              {
                                        if (request.IsScreen)
                                        {
                                                  participant.ProducerTracks.SecondaryAudioProducerId = request.ProducerId;
                                        }
                                        else
                                        {
                                                  participant.ProducerTracks.AudioProducerId = request.ProducerId;
                                        }
                              }
                              else
                              {
                                        participant.ProducerTracks.VideoProducerId = request.ProducerId;
                              }

                              AppLog.Log($"Producer registered for participant {request.ParticipantId}: producer={request.ProducerId}, kind={(request.IsAudio ? "audio" : "video")}, screen={request.IsScreen}, request={request.RequestId}.");
                              var producerResult = new MemberProduceSuccess
                              {
                                        ProducerId = request.ProducerId,
                                        RequestId = request.RequestId,
                                        IsAudio = request.IsAudio,
                                        IsScreen = request.IsScreen
                              };

                              // Resolve the awaited Hub invocation as soon as the server-side producer
                              // registry is updated. Notifications are secondary and must not gate the
                              // browser's mediasoup-client produce callback.
                              CompleteProducerRegistration(request.RequestId, request.ProducerId);
                              // Keep event acknowledgements for older clients and for local UI state.
                              await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.ProducerSuccess, producerResult);
                              if (!string.IsNullOrWhiteSpace(request.RequestId))
                              {
                                        await Clients.Group(request.MeetingId).SendAsync("ProducerRegistrationAcknowledged", new
                                        {
                                                  RequestId = request.RequestId,
                                                  ProducerId = request.ProducerId,
                                                  IsAudio = request.IsAudio,
                                                  IsScreen = request.IsScreen
                                        });
                              }
                              // Include IsScreen even when the shared response DTO in an older client
                              // package does not declare it. The client has a tolerant local DTO.
                              await Clients.GroupExcept(request.MeetingId, new List<string> { participant.ConnectionId }).SendAsync(ClientMethods.ReceiveProducerAvailable, new
                              {
                                        Kind = request.IsAudio ? "audio" : "video",
                                        ProducerId = request.ProducerId,
                                        ParticipantId = request.ParticipantId,
                                        IsScreen = request.IsScreen
                              });
                    }

                    public async Task ClientProducerCreationFailed(string meetingId, string participantId, string requestId, string error)
                    {
                              if (string.IsNullOrWhiteSpace(meetingId) || string.IsNullOrWhiteSpace(participantId) || string.IsNullOrWhiteSpace(requestId))
                              {
                                        return;
                              }

                              var errorMessage = string.IsNullOrWhiteSpace(error) ? "The SFU could not create the media producer." : error;
                              CompleteProducerRegistration(requestId, null, new HubException(errorMessage));
                              var response = new
                              {
                                        MeetingId = meetingId,
                                        ParticipantId = participantId,
                                        RequestId = requestId,
                                        Error = errorMessage
                              };

                              // A request-ID correlation lets the originating page fail fast rather than
                              // leaving mediasoup-client's produce() callback to time out 15 seconds later.
                              await Clients.Group(meetingId).SendAsync("ProducerRegistrationFailed", response);
                              AppLog.Log($"SFU producer registration failed for participant {participantId}, request {requestId}: {response.Error}");
                    }

                    public async Task SetClientConsumerParams(ParticipantConsumerResultRequest request)
                    {
                              // Deliver the consumer parameters only to the participant's current connection.
                              var participant = ConnectionService.GetParticipantSession(request.ParticipantId, request.MeetingId);
                              if (participant is null)
                              {
                                        AppLog.Log($"Dropping consumer {request.ConsumerId}; receiver {request.ParticipantId} is no longer active in meeting {request.MeetingId}.");
                                        return;
                              }

                              AppLog.Log($"Client consumer params return for user {participant.UserId} on member {request.MemberId}");
                              await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.ReceiveConsumerParameters, new ClientConsumerRtpResponse
                              {
                                        ParticipantId = request.MemberId,
                                        ProducerId = request.ProducerId,
                                        Kind = request.Kind,
                                        ConsumerId = request.ConsumerId,
                                        RtpParameters = request.RtpParameters
                              });
                    }

                    public async Task GetMeetingRouterRtpCapabilities(RouterRtpCapabilitiesRequest request)
                    {
                              var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x => x.Id == request.MeetingId);
                              if (meetingSession is not null && !string.IsNullOrWhiteSpace(meetingSession.RouterRtpCapabilites))
                              {
                                        var routerRtpCapabilities = meetingSession.RouterRtpCapabilites;
                                         await Clients.Caller.SendAsync(ClientMethods.ReceiveRouterRtpCapabilities, new RouterRtpCapabilitiesResponse { RouterRtpCapabilities = routerRtpCapabilities });
                              } 
                              else
                              {
                                        logger.LogWarning("Router RTP capabilities are not ready for meeting {MeetingId}; the client will receive them when the SFU router is ready.", request.MeetingId);
                              }
                    }

                    public async Task GetParticipantProducers(MembersStreamProducersRequest request) 
                    {
                              if (!ConnectionService.ConnectionCollection.Any(x => x.ConnectionId == Context.ConnectionId && x.MeetingId == request.MeetingId))
                              {
                                        AppLog.Log($"Ignoring producer snapshot request from a connection not active in meeting {request.MeetingId}.");
                                        return;
                              }
                              var participants = ConnectionService.ConnectionCollection.Where(x => x.ProducerTracks.IsProducing && x.MeetingId==request.MeetingId && x.IsWaitingRoom == false).ToList();
              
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
                              // Joining or rejoining a meeting must never complete its recording.
                              // Recorder completion is handled only by the explicit recording stop
                              // request or the recorder disconnect recovery lifecycle.
                              // AppLog.Log(JsonSerializer.Serialize(request));
                              var meetingSession = ConnectionService.MeetingSession.FirstOrDefault(x=>x.Id==request.MeetingId);
                              if(meetingSession is null) 
                              {
                                        AppLog.Log("Meeting session is being created again in JoinConferenceMeeting");
                                        meetingSession = new MeetingSession { Id = request.MeetingId, IsFetchingRtp = false };
                                        ConnectionService.MeetingSession.Add(meetingSession);
                              }
                              AppLog.Log($"A user {request.UserId} joined the meeting");
                              var user = await UserRepository.GetUserbyId(request.UserId);
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.UserId == request.UserId &&
                                        x.MeetingId == request.MeetingId &&
                                        x.ConnectionId == Context.ConnectionId);
                              if (participant is null)
                              {
                                        return;
                              }

                              // Enforce the host-first protocol before adding a participant to the
                              // active meeting group or marking their session as admitted.
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              if (meeting is null)
                              {
                                        throw new HubException("The requested meeting could not be found.");
                              }

                              participant.VideoEnabled = request.MemberSettings.VideoEnabled;
                              participant.AudioEnabled = request.MemberSettings.AudioEnabled;

                              var callerIsHost = string.Equals(participant.UserId, meeting.HostId, StringComparison.Ordinal) ||
                                        string.Equals(participant.ParticipantId, meeting.HostId, StringComparison.Ordinal) ||
                                        string.Equals(participant.Id, meeting.HostId, StringComparison.Ordinal);
                              var hostIsActive = ConnectionService.ConnectionCollection.Any(x =>
                                        x.MeetingId == request.MeetingId &&
                                        !x.IsWaitingRoom &&
                                        (string.Equals(x.UserId, meeting.HostId, StringComparison.Ordinal) ||
                                         string.Equals(x.ParticipantId, meeting.HostId, StringComparison.Ordinal) ||
                                         string.Equals(x.Id, meeting.HostId, StringComparison.Ordinal)));
                              // Start time only moves when an actual join is admitted, never when a
                              // waiting-room page merely loads meeting metadata.
                              var anyParticipantAlreadyAdmitted = ConnectionService.ConnectionCollection.Any(x =>
                                        x.MeetingId == request.MeetingId && !x.IsWaitingRoom);

                              if (meeting.IsHostFirstProtocol && !callerIsHost && !hostIsActive)
                              {
                                        participant.IsWaitingRoom = true;
                                        // Keep the waiting-room connection informed when the host arrives.
                                        await Groups.AddToGroupAsync(Context.ConnectionId, $"host-first-waiting:{request.MeetingId}");
                                        AppLog.Log($"Blocked admission for participant {participant.ParticipantId}; host {meeting.HostId} has not joined meeting {request.MeetingId}.");
                                        await Clients.Caller.SendAsync("HostFirstAdmissionBlocked");
                                        return;
                              }

                              await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"host-first-waiting:{request.MeetingId}");
                              await Groups.AddToGroupAsync(Context.ConnectionId, request.MeetingId);
                              participant.IsWaitingRoom = false;
                              if (!anyParticipantAlreadyAdmitted)
                              {
                                        meeting.StartTime = DateTimeOffset.UtcNow;
                                        await MeetingsRepository.UpdateMeeting(meeting);
                              }
                              AppLog.Log("Loaded participant who joined the meeting.");
                              var participants = ConnectionService.ConnectionCollection.Where(x => x.MeetingId == request.MeetingId && x.IsWaitingRoom == false).ToList();
                              var meetingMessages = await MeetingsRepository.GetMeetingChat(meeting.ChatRoomId);
                              await Clients.Caller.SendAsync(ClientMethods.JoinSuccess, new JoinMeetingResponse
                              {
                                        Meeting = new MeetingEntity {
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

                              if (meeting.IsHostFirstProtocol && callerIsHost)
                              {
                                        // Wake both pre-admission lobby users and already-admitted
                                        // users whose UI was gated while the host was away.
                                        await Clients.Group($"host-first-waiting:{request.MeetingId}").SendAsync("HostFirstHostAvailable");
                                        await Clients.Group(request.MeetingId).SendAsync("HostFirstHostAvailable");
                              }

                              if (!meetingSession.IsFetchingRtp && string.IsNullOrWhiteSpace(meetingSession.RouterRtpCapabilites))
                              {
                                        AppLog.Log($"Creating meeting router for meeting: {request.MeetingId}");
                                        meetingSession.IsFetchingRtp = true;
                                        await Clients.Group("server").SendAsync("CreateMeetingRouter", request.MeetingId);
                              }

                            //  await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId}).SendAsync(ClientMethods.ReceiveMemberJoined,new MemberJoinedResponse { Participant=new MeetingParticipantEntity { Id=participant.Id,UserName=participant.UserName,Camera=participant.VideoEnabled,Mic=participant.AudioEnabled,UserId=participant.UserId,Email=participant.Email,JoinTimeStamp=participant.JoinTimeStamp.UtcDateTime,MeetingId=participant.MeetingId} });
                              
                              await Clients.GroupExcept(meeting.Id, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveMemberJoined, new MemberJoinedResponse
                              {
                                        Participant = new MeetingParticipantEntity
                                        {
                                                  Id = participant.Id,
                                                  UserId = participant.UserId,
                                                  Email = participant.Email,
                                                  Camera = participant.VideoEnabled,
                                                  Mic = participant.AudioEnabled,
                                                  JoinTimeStamp = participant.JoinTimeStamp.UtcDateTime,
                                                  MeetingId = participant.MeetingId,
                                                  Screen = participant.IsPresenting,
                                                  UserName = participant.UserName,

                                        },
                              });



                    }

                    public async Task ToggleMemberTrack(MemberStreamToggleRequest request)
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.ParticipantId == request.ParticipantId &&
                                        x.MeetingId == request.MeetingId &&
                                        x.ConnectionId == Context.ConnectionId);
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
                    public async Task GetParticipantProducer(ParticipantProducerRequest request) 
                    {
                              var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x =>x.ParticipantId==request.ParticipantId && x.MeetingId == request.MeetingId);
                              if (participant is not null)
                              {
                                        if (participant.ProducerTracks.IsProducing)
                                        {
                                                  await Clients.Caller.SendAsync(ClientMethods.ReceiveMeetingProducers, new ParticipantProducerResponse
                                                  {
                                                            ParticipantId = participant.ParticipantId,
                                                            AudioProduceId = participant.ProducerTracks.AudioProducerId,
                                                            SecondaryAudioProduceId = participant.ProducerTracks.SecondaryAudioProducerId,
                                                            VideoProduceId = participant.ProducerTracks.VideoProducerId,

                                                  });
                                        }
                              }
                    }
                    public async Task GetMeetingConference(GetMeetingRequest request) 
                    {
                              if (request is null)
                              {
                                        throw new HubException("The meeting request is missing.");
                              }
                              if (string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.MeetingId))
                              {
                                        logger.LogWarning("Rejected meeting lookup with missing identifiers. MeetingId={MeetingId}, UserId={UserId}", request.MeetingId, request.UserId);
                                        throw new HubException("A meeting ID and user ID are required to load the meeting.");
                              }

                              AppLog.Log(request.UserId);
                              
                              var user = await UserRepository.GetUserbyId(request.UserId);

                              var meetingparticipants = ConnectionService.GetMeetingPartcipants(request.MeetingId);
                              if (ConnectionService.UidNames.Keys.Contains(request.MeetingId)==false) 
                              {
                                        ConnectionService.UidNames[request.MeetingId] = new List<string>();
                              }
                              
                              var names = ConnectionService.UidNames[request.MeetingId];
                              string name = string.Empty;
                             name = request.UserId.Length < 4 ? Guid.NewGuid().ToString().Substring(0, 4) : request.UserId.Substring(0, Math.Min(4, request.UserId.Length - 1));
                              if (names.Contains(name))
                              {
                                        name = Guid.NewGuid().ToString().Substring(0, 4);
                              }
                              ConnectionService.UidNames[request.MeetingId].Add(name);
                                         
                              request.UserName = string.IsNullOrWhiteSpace(request.UserName) ? name : request.UserName;
                              var id = request.UserId;
                              if (user is not null)
                              {
                                        id = user.Id;
                              }

                              var meetingDisplayName = user is null ? "USR-" + request.UserName : user.UserName;/* EnsureUniqueMeetingDisplayName(
                                        request.MeetingId,
                                        id,
                                        user is null ? "USR-" + request.UserName : user.UserName);*/
                              AppLog.Log(id);
                              /*   if (ConnectionService.ConnectionCollection.Where(x => x.ConnectionId == Context.ConnectionId).Any()) 
                              {
                              }*/
                              var participantSession = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.ConnectionId == Context.ConnectionId &&
                                        x.MeetingId == request.MeetingId &&
                                        x.UserId == id);
                              if(participantSession is null) 
                              {
                                        participantSession = new ParticipantSession
                                        {
                                                  Id = id,
                                                  ParticipantId=id,
                                                  UserName = meetingDisplayName,
                                                  Email = user is null ? request.UserName : user.Email,
                                                  UserId=id,
                                                  IsPresenting=false,
                                                  MeetingId=request.MeetingId,
                                                  ConnectionId=Context.ConnectionId,
                                                  JoinTimeStamp=DateTimeOffset.Now,
                                                  VideoEnabled=true,
                                                  AudioEnabled=true,
                                                  IsWaitingRoom=true
                                        };
                                        ConnectionService.UpsertSession(participantSession);
                              }
                              participantSession.UserName = meetingDisplayName;
                              // GetMeetingConference is a waiting-room metadata request, not an
                              // admission. This is also important when a new SignalR connection
                              // replaces a participant's old session during refresh/reconnect.
                              participantSession.IsWaitingRoom = true;
                              // Refresh after UpsertSession: the earlier snapshot predates this
                              // connection's registration and would omit the current participant,
                              // making ReceiveMeeting unable to restore its participant identity.
                              meetingparticipants = ConnectionService.GetMeetingPartcipants(request.MeetingId);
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
                                                  UserName = meetingDisplayName,
                                                  Email = user is null ? request.UserName : user.Email
                                        };    
                              }

                             
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              if (meeting is null)
                              {
                                        logger.LogWarning("Meeting lookup failed while loading conference. MeetingId={MeetingId}, UserId={UserId}, ConnectionId={ConnectionId}", request.MeetingId, id, Context.ConnectionId);
                                        throw new HubException("The requested meeting could not be found. Refresh the meeting link and try again.");
                              }
                              if (meeting.IsHostFirstProtocol && !string.Equals(id, meeting.HostId, StringComparison.Ordinal))
                              {
                                        await Groups.AddToGroupAsync(Context.ConnectionId, $"host-first-waiting:{request.MeetingId}");
                              }
                              if (meetingparticipants is null)
                              {
                                        logger.LogError("Participant session list was null while loading conference. MeetingId={MeetingId}, UserId={UserId}", request.MeetingId, id);
                                        throw new HubException("Unable to load the meeting participants. Please try again.");
                              }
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

                    public Task MemberScreenPresent(MemberScreenPresentRequest request)
                    {
                              if (request is null ||
                                        string.IsNullOrWhiteSpace(request.ParticipantId) ||
                                        string.IsNullOrWhiteSpace(request.MeetingId))
                              {
                                        throw new HubException("A participant ID and meeting ID are required to update screen-sharing state.");
                              }

                              try
                              {
                                        var participant = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                                  x.ParticipantId == request.ParticipantId &&
                                                  x.MeetingId == request.MeetingId &&
                                                  x.ConnectionId == Context.ConnectionId);
                                        if (participant is null)
                                        {
                                                  logger.LogWarning(
                                                            "Rejected screen-sharing state update for inactive participant. MeetingId={MeetingId}, ParticipantId={ParticipantId}, ConnectionId={ConnectionId}",
                                                            request.MeetingId,
                                                            request.ParticipantId,
                                                            Context.ConnectionId);
                                                  return Task.CompletedTask;
                                        }

                                        participant.IsPresenting = request.Action;
                                        logger.LogInformation(
                                                  "Updating screen-sharing state. MeetingId={MeetingId}, ParticipantId={ParticipantId}, IsPresenting={IsPresenting}",
                                                  request.MeetingId,
                                                  request.ParticipantId,
                                                  request.Action);
                                        return Clients.Group(request.MeetingId).SendAsync(
                                                  ClientMethods.ReceiveMemberPresent,
                                                  new MemberScreenPresentResponse
                                                  {
                                                            Action = request.Action,
                                                            ParticipantId = request.ParticipantId,
                                                            VideoProducerId = request.VideoProducerId,
                                                            AudioProducerId = request.AudioProducerId
                                                  },
                                                  Context.ConnectionAborted);
                              }
                              catch (Exception exception)
                              {
                                        logger.LogError(
                                                  exception,
                                                  "Failed to update or broadcast screen-sharing state. MeetingId={MeetingId}, ParticipantId={ParticipantId}, IsPresenting={IsPresenting}, ConnectionId={ConnectionId}",
                                                  request.MeetingId,
                                                  request.ParticipantId,
                                                  request.Action,
                                                  Context.ConnectionId);
                                        throw;
                              }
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
                              var participantSession = ConnectionService.ConnectionCollection.FirstOrDefault(x =>
                                        x.ParticipantId == request.ParticipantId &&
                                        x.MeetingId == request.MeetingId &&
                                        x.ConnectionId == Context.ConnectionId);

                              // Cleanup transports
                              if (participantSession is null) return;
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);

                              // Reset producer IDs
                              participantSession.ProducerTracks = new ParticipantProducerTracks
                              {
                                        AudioProducerId = string.Empty,
                                        SecondaryAudioProducerId = string.Empty,
                                        VideoProducerId = string.Empty
                              };

                              // Optionally, remove any consumer/transport info stored in session
                              await Clients.Group("server").SendAsync("CleanParticipant", new BaseServerRequestParams { MeetingId =request.MeetingId, ParticipantId = request.ParticipantId });
                              var id = request.UserName.Replace("USR-", "");
                              if (ConnectionService.UidNames[request.MeetingId].Contains(id))
                              {
                                        ConnectionService.UidNames[request.MeetingId].Remove(id);
                              }
                              AppLog.Log($"Cleaned up transports for participant {request.ParticipantId} in meeting {request.MeetingId}");

                              // Notify the client that cleanup is done
                            /*  await Clients.Client(participant.ConnectionId).SendAsync(ClientMethods.LeaveSuccess, new
                              {
                                        ParticipantId = participantId,
                                        MeetingId = meetingId
                              });*/

                              // Notify others
                              await Clients.GroupExcept(request.MeetingId, new List<string> { Context.ConnectionId }).SendAsync(ClientMethods.ReceiveParticipantLeft, new MemberLeftResponse
                                  {
                                            Reason = MeetingLeaveReason.USER,
                                            ParticipantId = participantSession.ParticipantId,
                                            IsHost = false
                                  });

                              await Groups.RemoveFromGroupAsync(Context.ConnectionId, request.MeetingId);
                              if (!string.IsNullOrWhiteSpace(meeting.ChatRoomId))
                              {
                                        await Groups.RemoveFromGroupAsync(Context.ConnectionId, meeting.ChatRoomId);
                              }
                              if (participantSession.ParticipantId == meeting.HostId)
                              {
                                        await Groups.RemoveFromGroupAsync(Context.ConnectionId, meeting.HostId);
                              }
                              
                              // Remove from the active-session collection before notifying the lobby.
                              ConnectionService.RemoveSession(participantSession.UserId, participantSession.ParticipantId, participantSession.MeetingId, participantSession.ConnectionId);
                              var leavingParticipantIsHost = meeting is not null &&
                                        (string.Equals(participantSession.UserId, meeting.HostId, StringComparison.Ordinal) ||
                                         string.Equals(participantSession.ParticipantId, meeting.HostId, StringComparison.Ordinal) ||
                                         string.Equals(participantSession.Id, meeting.HostId, StringComparison.Ordinal));
                              if (meeting?.IsHostFirstProtocol == true && leavingParticipantIsHost)
                              {
                                        await Clients.Group($"host-first-waiting:{request.MeetingId}").SendAsync("HostFirstHostUnavailable");
                                        await Clients.Group(request.MeetingId).SendAsync("HostFirstHostUnavailable");
                              }
                              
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
