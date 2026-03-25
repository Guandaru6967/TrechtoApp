using Microsoft.AspNetCore.SignalR.Client;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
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
                    
          }
}
