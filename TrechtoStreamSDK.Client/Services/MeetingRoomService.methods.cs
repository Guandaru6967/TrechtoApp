using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.RequestSchema;
using System.Security.Cryptography.X509Certificates;
namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    public async Task InvokeGetMemberProducers(string participantid) 
                    {
                              await connection!.InvokeAsync("GetParticipantProducer",new ParticipantProducerRequest { ParticipantId=participantid,MeetingId=MeetingVM!.Meeting.Id});
                    }
                    public async Task InvokeGetParticipantProducers() 
                    {
                              await connection!.InvokeAsync("GetParticipantProducers", new MembersStreamProducersRequest { MeetingId = MeetingVM!.Meeting.Id });
                    }
                    public async Task InvokeGetRecordingSessionToken() 
                    {
                              await connection!.InvokeAsync("RequestRecordingSessionToken", new RecordingSessionTokenRequest { ParticipantId = MeetingVM!.MeetingParticipant.UserId,MeetingId=MeetingVM!.Meeting.Id });
                    }
                    public async Task InvokeMemberPresenting(bool action)
                    {
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        try
                                        {
                                                  await connection!.InvokeAsync("MemberScreenPresent", new MemberScreenPresentRequest { Action = action, ParticipantId = MeetingVM!.MeetingParticipant.Id, MeetingId = MeetingVM!.Meeting.Id });
                                        }
                                        catch(System.TimeoutException e)
                                        {

                                        }
                              }
                    }
                    public async Task InvokeToggleMemberStream()
                    {
                              OnMemberStreamToggle?.Invoke(this, new EventArgs());
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        try
                                        {
                                                  await connection!.InvokeAsync("ToggleMemberTrack", new MemberStreamToggleRequest()
                                                  {
                                                            Audio = MeetingVM!.MeetingParticipant.Mic,
                                                            Video = MeetingVM!.MeetingParticipant.Camera,
                                                            MeetingId = MeetingVM!.Meeting.Id,
                                                            ParticipantId = MeetingVM!.MeetingParticipant.Id
                                                  });
                                        }
                                        catch(System.TimeoutException e) 
                                        {

                                        }
                              }
                    }
                    public async Task InvokeMemberRestore() 
                    {
                              await connection.InvokeAsync("MemberRestore", new SessionRestoreRequest { MeetingId = MeetingVM!.Meeting.Id, ParticipantId = MeetingVM!.MeetingParticipant.Id ,});
                    }
                    public async Task InvokeRestoreMeetingSession() 
                    {
                              await connection!.InvokeAsync("RestoreUserMeetingSession",new SessionRestoreRequest {
                                        MeetingId=MeetingVM!.Meeting.Id,
                                        ParticipantId=MeetingVM!.MeetingParticipant.Id,
                                        UserName=MeetingVM.MeetingParticipant.UserName,
                                        Email=MeetingVM.MeetingParticipant.Email,
                                        CameraEnabled = MeetingVM!.MeetingParticipant.Camera,
                                        MicrophoneEnabled = MeetingVM!.MeetingParticipant.Mic,
                                        IsPresenting = MeetingVM!.MeetingParticipant.Screen
                              });
                    }
                    public async Task InvokeCreateRecvTransport()
                    {
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        await connection!.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest { IsReceiver = true, MeetingId = MeetingVM!.Meeting.Id, ParticipantId = MeetingVM!.MeetingParticipant.Id });
                              }
                    }
                    public async Task InvokeCreateSendTransport()
                    {
                              AppLog.Log("Creating participant transport .");
                              await connection!.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest { IsReceiver = false, MeetingId = MeetingVM!.Meeting.Id, ParticipantId = MeetingVM!.MeetingParticipant.Id });
                    }
                    public async Task InvokeRequestNewTransports()
                    {
                              await connection!.InvokeAsync("RequestNewTransports", new ParticipantTransportRequest
                              {
                                        MeetingId = MeetingVM!.Meeting.Id,
                                        ParticipantId = MeetingVM.MeetingParticipant.Id
                              });
                    }
                    public async Task InvokeGetRouterRtpCapabilites() 
                    {
                              await connection!.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest {MeetingId=MeetingVM!.Meeting.Id });
                    }
                    [JSInvokable]
                    public async Task<string> SendClientProducerRtpParams(string rtpParameters, string kind, string requestId, bool isScreen)
                    {
                              // The Hub waits for the SFU to create/register the producer and returns its
                              // actual ID. This closes the race where the media page re-renders or SignalR
                              // group membership changes before the out-of-band acknowledgement arrives.
                              return await connection!.InvokeAsync<string>("CreateClientProducerRtpParams", new ServerCreateProducerRequest
                              {
                                        MeetingId = MeetingVM!.Meeting.Id,
                                        ParticipantId = MeetingVM.MeetingParticipant.Id,
                                        Kind = kind,
                                        RtpParameters = rtpParameters,
                                        RequestId = requestId,
                                        IsScreen = isScreen
                              });
                    }
                    public async Task InvokeLeaveMeeting() 
                    {
                              if (connection!.State == HubConnectionState.Connected)
                              {
                                        try
                                        {
                                                  await connection!.InvokeAsync("LeaveConferenceMeeting", new MeetingLeaveRequest
                                                  {
                                                            UserId = MeetingVM!.MeetingParticipant.UserId,
                                                            ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                                            MeetingId = MeetingVM!.Meeting.Id,
                                                  });
                                        }
                                        catch (System.TimeoutException e)
                                        {

                                        }
                              }
                    }
                    public async Task InvokeCreateConsumer(string participantid,string rtpCapabilities,string producerid,string kind) 
                    {
                              lock (ConsumerProducerRequestsLock)
                              {
                                        if (!ConsumerProducerRequests.Add(producerid))
                                        {
                                                  return;
                                        }
                              }
                              try
                              {
                                        await connection!.InvokeAsync("CreateClientConsumerRtpParams", new ServerCreateConsumerRequest
                                        {
                                                  MeetingId = MeetingVM!.Meeting.Id,
                                                  ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                                  Kind = kind,
                                                  ProducerId = producerid,
                                                  RtpCabapilities = rtpCapabilities,
                                                  MemberId = participantid
                                        });
                              }
                              catch
                              {
                                        lock (ConsumerProducerRequestsLock)
                                        {
                                                  ConsumerProducerRequests.Remove(producerid);
                                        }
                                        throw;
                              }
                    }
                    public async Task InvokeHostWaitingLobby() 
                    {
                              await connection!.InvokeAsync("OnHostWaitingLobby", new ParticipantWaitingRoomRequest { MeetingId = MeetingVM!.Meeting.Id, ParticipantId = MeetingVM!.MeetingParticipant.Id });
                    }
          }
}
