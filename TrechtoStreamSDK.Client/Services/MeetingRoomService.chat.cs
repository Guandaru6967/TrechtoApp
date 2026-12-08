using Microsoft.AspNetCore.SignalR.Client;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Entities;
using TrechtoStreamSDK.Client.Services.Models;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    public List<ChatMessageEntity> ChatMessages { get; set; } = new List<ChatMessageEntity>();

                    private HubConnection? _chatAttachmentNotificationConnection;
                    private IDisposable? _chatAttachmentNotificationSubscription;
                    private IDisposable? _chatAttachmentDeletedSubscription;
                    private IDisposable? _chatAttachmentBadgeSubscription;

                    public event EventHandler? OnChatAttachmentsChanged;
                    public event EventHandler? OnChatAttachmentReceived;

                    /// <summary>
                    /// Registers the live attachment notification once for the current hub connection.
                    /// Upload and delete events are scoped to the current meeting/chat room; each client
                    /// fetches its own short-lived download tickets through the authorized hub method.
                    /// </summary>
                    public void EnsureChatAttachmentNotificationsRegistered()
                    {
                              if (connection is null)
                                        return;

                              if (ReferenceEquals(_chatAttachmentNotificationConnection, connection) &&
                                  _chatAttachmentNotificationSubscription is not null)
                                        return;

                              _chatAttachmentNotificationSubscription?.Dispose();
                              _chatAttachmentDeletedSubscription?.Dispose();
                              _chatAttachmentBadgeSubscription?.Dispose();
                              _chatAttachmentNotificationConnection = connection;
                              // Keep the original two-argument notification for clients that may
                              // still be connected during a rolling deployment.
                              _chatAttachmentNotificationSubscription = connection.On<string, string>(
                                  "ChatAttachmentUploaded",
                                  (meetingId, chatRoomId) =>
                                  {
                                            var meeting = MeetingVM?.Meeting;
                                            if (meeting is null ||
                                                !string.Equals(meeting.Id, meetingId, StringComparison.Ordinal) ||
                                                !string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal))
                                                      return;

                                            OnChatAttachmentsChanged?.Invoke(this, EventArgs.Empty);
                                  });
                              // The V2 event includes the uploader display name, allowing the uploader
                              // to avoid seeing their own upload as unread while members get a New badge.
                              _chatAttachmentBadgeSubscription = connection.On<string, string, string>(
                                  "ChatAttachmentUploadedV2",
                                  (meetingId, chatRoomId, uploadedByName) =>
                                  {
                                            var meeting = MeetingVM?.Meeting;
                                            if (meeting is null ||
                                                !string.Equals(meeting.Id, meetingId, StringComparison.Ordinal) ||
                                                !string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal))
                                                      return;

                                            if (!string.Equals(MeetingVM?.MeetingParticipant?.UserName, uploadedByName, StringComparison.Ordinal))
                                                      OnChatAttachmentReceived?.Invoke(this, EventArgs.Empty);
                                  });
                              _chatAttachmentDeletedSubscription = connection.On<string, string>(
                                  "ChatAttachmentDeleted",
                                  (meetingId, chatRoomId) =>
                                  {
                                            var meeting = MeetingVM?.Meeting;
                                            if (meeting is null ||
                                                !string.Equals(meeting.Id, meetingId, StringComparison.Ordinal) ||
                                                !string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal))
                                                      return;

                                            OnChatAttachmentsChanged?.Invoke(this, EventArgs.Empty);
                                  });
                    }

                    public async Task<ChatAttachmentListResponse> GetChatAttachments()
                    {
                              if (connection is null || connection.State != HubConnectionState.Connected || MeetingVM?.Meeting is null)
                                        throw new InvalidOperationException("The meeting connection is not ready. Reconnect before loading attachments.");

                              return await connection.InvokeAsync<ChatAttachmentListResponse>(
                                  "GetChatAttachments",
                                  new ChatAttachmentListRequest
                                  {
                                            MeetingId = MeetingVM.Meeting.Id,
                                            ChatRoomId = MeetingVM.Meeting.ChatRoomId
                                  });
                    }

                    public async Task<ChatAttachmentUploadTicketResponse> CreateChatAttachmentUploadTicket(string fileName, long sizeBytes)
                    {
                              if (connection is null || connection.State != HubConnectionState.Connected || MeetingVM?.Meeting is null)
                                        throw new InvalidOperationException("The meeting connection is not ready. Reconnect before uploading attachments.");

                              return await connection.InvokeAsync<ChatAttachmentUploadTicketResponse>(
                                  "CreateChatAttachmentUploadTicket",
                                  new ChatAttachmentUploadTicketRequest
                                  {
                                            MeetingId = MeetingVM.Meeting.Id,
                                            ChatRoomId = MeetingVM.Meeting.ChatRoomId,
                                            FileName = fileName,
                                            SizeBytes = sizeBytes
                                  });
                    }

                    public async Task<bool> DeleteChatAttachment(string attachmentId)
                    {
                              if (connection is null || connection.State != HubConnectionState.Connected || MeetingVM?.Meeting is null)
                                        throw new InvalidOperationException("The meeting connection is not ready. Reconnect before deleting attachments.");

                              return await connection.InvokeAsync<bool>(
                                  "DeleteChatAttachment",
                                  new ChatAttachmentDeleteRequest
                                  {
                                            MeetingId = MeetingVM.Meeting.Id,
                                            ChatRoomId = MeetingVM.Meeting.ChatRoomId,
                                            AttachmentId = attachmentId
                                  });
                    }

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
