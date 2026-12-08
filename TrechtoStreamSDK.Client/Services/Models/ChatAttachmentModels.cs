namespace TrechtoStreamSDK.Client.Services.Models;

public sealed class ChatAttachmentListRequest
{
    public string MeetingId { get; set; } = string.Empty;
    public string ChatRoomId { get; set; } = string.Empty;
}

public sealed class ChatAttachmentListResponse
{
    public bool CanUpload { get; set; }
    public List<ChatAttachmentInfo> Attachments { get; set; } = new();
}

public sealed class ChatAttachmentInfo
{
    public string Id { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string UploadedByName { get; set; } = string.Empty;
    public DateTimeOffset UploadedAtUtc { get; set; }
    public string DownloadTicket { get; set; } = string.Empty;
    public bool CanDelete { get; set; }
}

public sealed class ChatAttachmentUploadTicketRequest
{
    public string MeetingId { get; set; } = string.Empty;
    public string ChatRoomId { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
}

public sealed class ChatAttachmentUploadTicketResponse
{
    public string Ticket { get; set; } = string.Empty;
}

public sealed class ChatAttachmentDeleteRequest
{
    public string MeetingId { get; set; } = string.Empty;
    public string ChatRoomId { get; set; } = string.Empty;
    public string AttachmentId { get; set; } = string.Empty;
}
