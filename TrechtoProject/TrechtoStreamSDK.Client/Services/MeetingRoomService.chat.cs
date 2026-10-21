using Microsoft.AspNetCore.SignalR.Client;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Entities;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    public List<ChatMessageEntity> ChatMessages { get; set; } = new List<ChatMessageEntity>();
                    public async Task SendChatMessage(string sendmessage)
                    {
                              await connection.InvokeAsync(ServerHubMethods.SendMeetingMessage,new SendMessageRequest 
                              {
                                        ChatRoomId=MeetingVM.Meeting.ChatRoomId,
                                        MeetingId=MeetingVM.Meeting.Id,
                                        Timestamp=DateTimeOffset.Now,
                                        SenderUserName=MeetingVM.MeetingParticipant.UserName,
                                        SenderId=MeetingVM.MeetingParticipant.Id,
                                        Message=sendmessage
                              });
                    }
          }
}
