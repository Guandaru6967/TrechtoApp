using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    public async Task InvokeGetParticipantProducers() 
                    {
                              await connection.InvokeAsync("GetParticipantProducers", new MembersStreamProducersRequest { MeetingId = MeetingVM.Meeting.Id });
                    }
                    public async Task InvokeCreateRecvTransport() 
                    {
                              await connection.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest  { IsReceiver=true,MeetingId=MeetingVM.Meeting.Id,ParticipantId=MeetingVM.MeetingParticipant.Id});
                    }
                    public async Task InvokeCreateSendTransport()
                    {
                              await connection.InvokeAsync("CreateParticipantTransport", new ParticipantTransportRequest { IsReceiver = false, MeetingId = MeetingVM.Meeting.Id, ParticipantId = MeetingVM.MeetingParticipant.Id });
                    }
                    public async Task InvokeGetRouterRtpCapabilites() 
                    {
                              await connection.InvokeAsync("GetMeetingRouterRtpCapabilities", new RouterRtpCapabilitiesRequest {MeetingId=MeetingVM.Meeting.Id });
                    }
                    [JSInvokable]
                    public async Task SendClientProducerRtpParams(string rtpParameters,string kind) 
                    {
                              await connection.InvokeAsync("CreateClientProducerRtpParams", new ServerCreateProducerRequest
                              { MeetingId = MeetingVM.Meeting.Id ,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id,
                                        Kind=kind,
                                        RtpParameters= rtpParameters,});
                    }

                    public async Task InvokeCreateConsumer(string rtpCapabilities,string producerid,string kind) 
                    {
                            await   connection.InvokeAsync("CreateClientConsumerRtpParams",new ServerCreateConsumerRequest 
                              {
                                        MeetingId=MeetingVM.Meeting.Id,
                                        ParticipantId=MeetingVM.MeetingParticipant.Id,
                                        Kind=kind,
                                        ProducerId=producerid,
                                        RtpCabapilities=rtpCapabilities,
                              } );
                    }

          }
}
