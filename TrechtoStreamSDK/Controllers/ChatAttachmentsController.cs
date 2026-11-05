using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using TrechtoStreamingSDK.Services;
using TrechtoStreamSDK.Hubs;

namespace TrechtoStreamingSDK.Controllers;

[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("api/meetings/chat-attachments")]
public sealed class ChatAttachmentsController : ControllerBase
{
    private const long RequestLimitBytes = ChatAttachmentStorageService.MaxUploadBytes + (1024L * 1024L);

    private readonly IMeetingsRepository _meetingsRepository;
    private readonly IChatAttachmentStorageService _storage;
    private readonly ChatAttachmentTicketService _tickets;
    private readonly ILogger<ChatAttachmentsController> _logger;
    private readonly IHubContext<MeetingHub> _hubContext;

    public ChatAttachmentsController(
        IMeetingsRepository meetingsRepository,
        IChatAttachmentStorageService storage,
        ChatAttachmentTicketService tickets,
        ILogger<ChatAttachmentsController> logger,
        IHubContext<MeetingHub> hubContext)
    {
        _meetingsRepository = meetingsRepository;
        _storage = storage;
        _tickets = tickets;
        _logger = logger;
        _hubContext = hubContext;
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(RequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimitBytes)]
    public async Task<IActionResult> Upload(
        [FromForm(Name = "ticket")] string? ticket,
        [FromForm(Name = "file")] IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (!_tickets.TryValidateTicket(ticket, "upload", consumeUploadNonce: false, out var payload) || !payload.CanUpload)
            return Unauthorized(new { Message = "The upload permission is invalid or has expired. Try selecting the file again." });

        if (file is null || file.Length <= 0)
            return BadRequest(new { Message = "Choose a non-empty file to upload." });

        if (file.Length > ChatAttachmentStorageService.MaxUploadBytes || file.Length != payload.SizeBytes)
            return BadRequest(new { Message = "Attachments are limited to 25 MB. The selected file size does not match the upload request." });

        // Consume the signed upload ticket before the final authorization check and write.
        // A ticket can only complete one upload, even if the browser retries concurrently.
        if (!_tickets.TryValidateTicket(ticket, "upload", consumeUploadNonce: true, out payload) || !payload.CanUpload)
            return Unauthorized(new { Message = "This upload permission has already been used or has expired. Please retry." });

        // Recheck the live meeting/chat-mode rules immediately before accepting the bytes.
        if (!await IsChatUploadStillAllowedAsync(payload.MeetingId, payload.ChatRoomId, payload.ParticipantId, payload.IsHost))
            return StatusCode(StatusCodes.Status403Forbidden, new { Message = "Your upload permission is no longer valid for this chat mode." });

        try
        {
            await using var source = file.OpenReadStream();
            var record = await _storage.SaveAsync(
                payload.MeetingId,
                payload.ChatRoomId,
                payload.FileName,
                file.ContentType,
                payload.ParticipantId,
                payload.ParticipantName,
                payload.SizeBytes,
                source,
                cancellationToken);

            // The file has been saved successfully. Notify everyone currently in this
            // meeting; each client then asks the hub for its own download ticket.
            // Notification failure must not turn a successful file save into a failed upload.
            try
            {
                await _hubContext.Clients
                    .Group(payload.MeetingId)
                    .SendCoreAsync(
                        "ChatAttachmentUploaded",
                        new object?[] { payload.MeetingId, payload.ChatRoomId },
                        CancellationToken.None);
                await _hubContext.Clients
                    .Group(payload.MeetingId)
                    .SendCoreAsync(
                        "ChatAttachmentUploadedV2",
                        new object?[] { payload.MeetingId, payload.ChatRoomId, record.UploadedByName },
                        CancellationToken.None);
            }
            catch (Exception notificationException)
            {
                _logger.LogWarning(notificationException,
                    "Attachment {AttachmentId} was saved but the live notification could not be delivered. MeetingId={MeetingId}, ChatRoomId={ChatRoomId}",
                    record.Id,
                    payload.MeetingId,
                    payload.ChatRoomId);
            }

            return Ok(new
            {
                AttachmentId = record.Id,
                FileName = record.FileName,
                SizeBytes = record.SizeBytes
            });
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status408RequestTimeout, new { Message = "The upload was interrupted. Please retry." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Chat attachment upload failed. MeetingId={MeetingId}, ChatRoomId={ChatRoomId}, ParticipantId={ParticipantId}",
                payload.MeetingId,
                payload.ChatRoomId,
                payload.ParticipantId);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { Message = "The file could not be saved. Please try again." });
        }
    }

    [HttpGet("download")]
    public async Task<IActionResult> Download([FromQuery] string? ticket, CancellationToken cancellationToken)
    {
        if (!_tickets.TryValidateTicket(ticket, "download", consumeUploadNonce: false, out var payload))
            return Unauthorized(new { Message = "The download link has expired. Refresh the chat attachments and try again." });

        if (!await IsChatRoomStillCurrentAsync(payload.MeetingId, payload.ChatRoomId))
            return StatusCode(StatusCodes.Status403Forbidden, new { Message = "This attachment no longer belongs to the active meeting chat room." });

        var record = await _storage.GetAsync(
            payload.MeetingId,
            payload.ChatRoomId,
            payload.AttachmentId,
            cancellationToken);
        if (record is null)
            return NotFound();

        var stream = await _storage.OpenReadAsync(
            payload.MeetingId,
            payload.ChatRoomId,
            payload.AttachmentId,
            cancellationToken);
        if (stream is null)
            return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "no-store, private";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        // Force download rather than rendering user-supplied content as active web content.
        return File(stream, "application/octet-stream", record.FileName, enableRangeProcessing: true);
    }

    private async Task<bool> IsChatRoomStillCurrentAsync(string meetingId, string chatRoomId)
    {
        var meeting = await _meetingsRepository.GetMeeting(meetingId);
        return meeting is not null &&
               string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal);
    }

    private async Task<bool> IsChatUploadStillAllowedAsync(
        string meetingId, string chatRoomId, string participantId, bool ticketSaysHost)
    {
        var meeting = await _meetingsRepository.GetMeeting(meetingId);
        if (meeting is null || !string.Equals(meeting.ChatRoomId, chatRoomId, StringComparison.Ordinal))
            return false;

        var isCurrentHost = string.Equals(meeting.HostId, participantId, StringComparison.Ordinal);
        if (ticketSaysHost != isCurrentHost)
            return false;

        // The host can always upload. Other admitted participants can upload in ALL/NONE
        // modes, but a switch to HOSTONLY invalidates any outstanding member upload ticket.
        if (isCurrentHost)
            return true;

        var settings = await _meetingsRepository.GetMeetingSettings(meetingId);
        return settings is not null && settings.MeetingChatMode != MeetingChatMode.HOSTONLY;
    }

}
