using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrechtoStreamingSDK.Services;

public sealed class ChatAttachmentTicketPayload
{
    public string Purpose { get; set; } = string.Empty;
    public string MeetingId { get; set; } = string.Empty;
    public string ChatRoomId { get; set; } = string.Empty;
    public string ParticipantId { get; set; } = string.Empty;
    public string ParticipantName { get; set; } = string.Empty;
    public bool IsHost { get; set; }
    public bool CanUpload { get; set; }
    public string AttachmentId { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public long ExpiresAtUnix { get; set; }
    public string Nonce { get; set; } = string.Empty;
}

/// <summary>
/// Issues short-lived, signed tickets from an already-authorized SignalR connection.
/// The HTTP upload/download endpoints validate these tickets instead of trusting
/// participant IDs supplied by the browser.
/// </summary>
public sealed class ChatAttachmentTicketService
{
    private readonly byte[] _signingKey;
    private readonly ConcurrentDictionary<string, long> _consumedUploadNonces = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ChatAttachmentTicketService(IConfiguration configuration)
    {
        var secret = configuration["JwtSettings:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException(
                "JwtSettings:SecretKey must contain at least 32 UTF-8 bytes to sign chat attachment tickets.");
        }

        _signingKey = Encoding.UTF8.GetBytes(secret);
    }

    public string CreateUploadTicket(
        string meetingId,
        string chatRoomId,
        string participantId,
        string participantName,
        bool isHost,
        string fileName,
        long sizeBytes)
    {
        return CreateTicket(new ChatAttachmentTicketPayload
        {
            Purpose = "upload",
            MeetingId = meetingId,
            ChatRoomId = chatRoomId,
            ParticipantId = participantId,
            ParticipantName = participantName,
            IsHost = isHost,
            CanUpload = true,
            FileName = NormalizeFileName(fileName),
            SizeBytes = sizeBytes,
            ExpiresAtUnix = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
            Nonce = Guid.NewGuid().ToString("N")
        });
    }

    public string CreateDownloadTicket(
        string meetingId,
        string chatRoomId,
        string participantId,
        string participantName,
        bool isHost,
        string attachmentId)
    {
        return CreateTicket(new ChatAttachmentTicketPayload
        {
            Purpose = "download",
            MeetingId = meetingId,
            ChatRoomId = chatRoomId,
            ParticipantId = participantId,
            ParticipantName = participantName,
            IsHost = isHost,
            AttachmentId = attachmentId,
            ExpiresAtUnix = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds(),
            Nonce = Guid.NewGuid().ToString("N")
        });
    }

    public bool TryValidateTicket(
        string? ticket,
        string expectedPurpose,
        bool consumeUploadNonce,
        out ChatAttachmentTicketPayload payload)
    {
        payload = new ChatAttachmentTicketPayload();
        if (string.IsNullOrWhiteSpace(ticket) || ticket.Length > 8192) return false;

        var separator = ticket.IndexOf('.');
        if (separator <= 0 || separator == ticket.Length - 1) return false;

        var encodedPayload = ticket[..separator];
        var encodedSignature = ticket[(separator + 1)..];

        try
        {
            var suppliedSignature = FromBase64Url(encodedSignature);
            var expectedSignature = HMACSHA256.HashData(
                _signingKey,
                Encoding.UTF8.GetBytes(encodedPayload));

            if (suppliedSignature.Length != expectedSignature.Length ||
                !CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedSignature))
            {
                return false;
            }

            var json = FromBase64Url(encodedPayload);
            payload = JsonSerializer.Deserialize<ChatAttachmentTicketPayload>(json, JsonOptions)
                ?? new ChatAttachmentTicketPayload();

            if (!string.Equals(payload.Purpose, expectedPurpose, StringComparison.Ordinal) ||
                payload.ExpiresAtUnix <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                string.IsNullOrWhiteSpace(payload.MeetingId) ||
                string.IsNullOrWhiteSpace(payload.ChatRoomId) ||
                string.IsNullOrWhiteSpace(payload.ParticipantId) ||
                string.IsNullOrWhiteSpace(payload.Nonce) ||
                (expectedPurpose == "download" &&
                    (string.IsNullOrEmpty(payload.AttachmentId) ||
                     payload.AttachmentId.Length != 32 ||
                     !payload.AttachmentId.All(Uri.IsHexDigit))) ||
                (expectedPurpose == "upload" &&
                    (payload.SizeBytes <= 0 || payload.SizeBytes > ChatAttachmentStorageService.MaxUploadBytes ||
                     string.IsNullOrWhiteSpace(payload.FileName) || !payload.CanUpload)))
            {
                payload = new ChatAttachmentTicketPayload();
                return false;
            }

            if (consumeUploadNonce)
            {
                PruneExpiredNonces();
                if (!string.Equals(expectedPurpose, "upload", StringComparison.Ordinal) ||
                    !_consumedUploadNonces.TryAdd(payload.Nonce, payload.ExpiresAtUnix))
                {
                    payload = new ChatAttachmentTicketPayload();
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            payload = new ChatAttachmentTicketPayload();
            return false;
        }
    }

    private string CreateTicket(ChatAttachmentTicketPayload payload)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var encodedPayload = ToBase64Url(json);
        var signature = HMACSHA256.HashData(_signingKey, Encoding.UTF8.GetBytes(encodedPayload));
        return $"{encodedPayload}.{ToBase64Url(signature)}";
    }

    private void PruneExpiredNonces()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var entry in _consumedUploadNonces)
        {
            if (entry.Value <= now)
                _consumedUploadNonces.TryRemove(entry.Key, out _);
        }
    }

    private static string NormalizeFileName(string value)
    {
        var name = Path.GetFileName((value ?? string.Empty).Replace('\\', '/'));
        var safe = new string(name.Where(c => !char.IsControl(c)).Take(160).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(safe) ? "attachment" : safe;
    }

    private static string ToBase64Url(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized += (normalized.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            0 => string.Empty,
            _ => throw new FormatException("Invalid base64url value.")
        };
        return Convert.FromBase64String(normalized);
    }
}
