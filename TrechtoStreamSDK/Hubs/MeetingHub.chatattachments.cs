using Microsoft.AspNetCore.SignalR;
using StreamingSDK.Domain.Interfaces;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Client.Services.Models;

namespace TrechtoStreamSDK.Hubs;

public partial class MeetingHub
{
    private const long MaxChatAttachmentBytes = 25L * 1024L * 1024L;

    /// <summary>
    /// Returns the files for the current meeting's chat room. The caller must be an
    /// admitted participant on this exact SignalR connection. Downloads are available
    /// in every chat mode; upload permission is returned separately.
    /// </summary>
    public async Task<ChatAttachmentListResponse> GetChatAttachments(ChatAttachmentListRequest request)
    {
        if (request is null)
            throw new HubException("A meeting and chat-room request is required.");

        var access = await ResolveChatAttachmentAccessAsync(request.MeetingId, request.ChatRoomId);
        var records = await ChatAttachmentStorage.ListAsync(access.MeetingId, access.ChatRoomId, Context.ConnectionAborted);
        var response = new ChatAttachmentListResponse { CanUpload = access.CanUpload };

        foreach (var record in records)
        {
            response.Attachments.Add(new ChatAttachmentInfo
            {
                Id = record.Id,
                FileName = record.FileName,
                SizeBytes = record.SizeBytes,
                UploadedByName = record.UploadedByName,
                UploadedAtUtc = record.UploadedAtUtc,
                CanDelete = string.Equals(record.UploadedById, access.ParticipantId, StringComparison.Ordinal),
                DownloadTicket = ChatAttachmentTickets.CreateDownloadTicket(
                    access.MeetingId,
                    access.ChatRoomId,
                    access.ParticipantId,
                    access.ParticipantName,
                    access.IsHost,
                    record.Id)
            });
        }

        return response;
    }

    /// <summary>
    /// Deletes an attachment only for the participant who uploaded it.
    /// The caller identity is resolved from the live SignalR connection.
    /// </summary>
    public async Task<bool> DeleteChatAttachment(ChatAttachmentDeleteRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.AttachmentId))
            throw new HubException("An attachment ID is required.");

        var access = await ResolveChatAttachmentAccessAsync(request.MeetingId, request.ChatRoomId);
        var record = await ChatAttachmentStorage.GetAsync(
            access.MeetingId,
            access.ChatRoomId,
            request.AttachmentId,
            Context.ConnectionAborted);

        if (record is null)
            return false;

        if (!string.Equals(record.UploadedById, access.ParticipantId, StringComparison.Ordinal))
            throw new HubException("You can only delete attachments that you uploaded.");

        var deleted = await ChatAttachmentStorage.DeleteAsync(
            access.MeetingId,
            access.ChatRoomId,
            request.AttachmentId,
            access.ParticipantId,
            Context.ConnectionAborted);

        if (!deleted)
            return false;

        try
        {
            await Clients.Group(access.MeetingId).SendAsync(
                "ChatAttachmentDeleted",
                access.MeetingId,
                access.ChatRoomId,
                CancellationToken.None);
        }
        catch (Exception notificationException)
        {
            logger.LogWarning(notificationException,
                "Attachment {AttachmentId} was deleted but the live notification could not be delivered. MeetingId={MeetingId}, ChatRoomId={ChatRoomId}",
                request.AttachmentId,
                access.MeetingId,
                access.ChatRoomId);
        }

        return true;
    }

    /// <summary>
    /// Issues a one-use upload ticket to participants authorized by the current chat mode.
    /// The bytes are uploaded through HTTP so the 25 MB file does not travel as a SignalR message.
    /// </summary>
    public async Task<ChatAttachmentUploadTicketResponse> CreateChatAttachmentUploadTicket(
        ChatAttachmentUploadTicketRequest request)
    {
        if (request is null)
            throw new HubException("An upload request is required.");

        var access = await ResolveChatAttachmentAccessAsync(request.MeetingId, request.ChatRoomId);
        if (!access.CanUpload)
            throw new HubException("Members cannot upload attachments while chat is set to Host Only.");

        if (request.SizeBytes <= 0 || request.SizeBytes > MaxChatAttachmentBytes)
            throw new HubException("Attachments must be between 1 byte and 25 MB.");

        if (string.IsNullOrWhiteSpace(request.FileName))
            throw new HubException("A file name is required.");

        return new ChatAttachmentUploadTicketResponse
        {
            Ticket = ChatAttachmentTickets.CreateUploadTicket(
                access.MeetingId,
                access.ChatRoomId,
                access.ParticipantId,
                access.ParticipantName,
                access.IsHost,
                request.FileName,
                request.SizeBytes)
        };
    }

    private async Task<ChatAttachmentAccess> ResolveChatAttachmentAccessAsync(string? meetingId, string? chatRoomId)
    {
        if (string.IsNullOrWhiteSpace(meetingId) || string.IsNullOrWhiteSpace(chatRoomId))
            throw new HubException("Meeting ID and chat-room ID are required.");

        // Derive the caller from the active SignalR connection. Never trust a participant
        // ID supplied by the browser for upload or download authorization.
        var participant = ConnectionService.ConnectionCollection.LastOrDefault(x =>
            x.ConnectionId == Context.ConnectionId &&
            x.MeetingId == meetingId &&
            !x.IsWaitingRoom);

        if (participant is null)
            throw new HubException("You must be admitted to the meeting to access attachments.");

        var meeting = await MeetingsRepository.GetMeeting(meetingId);
        if (meeting is null || !string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal))
            throw new HubException("The requested chat room does not belong to this meeting.");

        var settings = await MeetingsRepository.GetMeetingSettings(meetingId);

        var isHost = string.Equals(participant.UserId, meeting.HostId, StringComparison.Ordinal) ||
                     string.Equals(participant.ParticipantId, meeting.HostId, StringComparison.Ordinal) ||
                     string.Equals(participant.Id, meeting.HostId, StringComparison.Ordinal);

        var effectiveParticipantId = isHost
            ? meeting.HostId
            : !string.IsNullOrWhiteSpace(participant.UserId)
                ? participant.UserId
                : !string.IsNullOrWhiteSpace(participant.ParticipantId)
                    ? participant.ParticipantId
                    : participant.Id;

        if (string.IsNullOrWhiteSpace(effectiveParticipantId))
            throw new HubException("Your meeting participant identity could not be resolved.");

        // Host upload is always permitted. Non-host members can upload unless the
        // current mode is HOSTONLY. Missing settings fail closed for member uploads.
        var canUpload = isHost || (settings is not null && settings.MeetingChatMode != MeetingChatMode.HOSTONLY);

        return new ChatAttachmentAccess(
            meetingId,
            chatRoomId,
            effectiveParticipantId,
            participant.UserName,
            isHost,
            canUpload);
    }


    private sealed record ChatAttachmentAccess(
        string MeetingId,
        string ChatRoomId,
        string ParticipantId,
        string ParticipantName,
        bool IsHost,
        bool CanUpload);
}
