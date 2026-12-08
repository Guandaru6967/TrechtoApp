using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TrechtoStreamingSDK.Services;

public sealed class ChatAttachmentStorageRecord
{
    public string Id { get; set; } = string.Empty;
    public string MeetingId { get; set; } = string.Empty;
    public string ChatRoomId { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public string UploadedById { get; set; } = string.Empty;
    public string UploadedByName { get; set; } = string.Empty;
    public DateTimeOffset UploadedAtUtc { get; set; }
}

public interface IChatAttachmentStorageService
{
    Task<ChatAttachmentStorageRecord> SaveAsync(
        string meetingId,
        string chatRoomId,
        string fileName,
        string contentType,
        string uploadedById,
        string uploadedByName,
        long expectedSize,
        Stream source,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatAttachmentStorageRecord>> ListAsync(
        string meetingId,
        string chatRoomId,
        CancellationToken cancellationToken = default);

    Task<ChatAttachmentStorageRecord?> GetAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        CancellationToken cancellationToken = default);

    Task<Stream?> OpenReadAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        string uploadedById,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Stores chat files outside wwwroot. The folder hierarchy is meeting/chat-room scoped,
/// and JSON metadata is persisted beside each binary file so records survive app restarts.
/// </summary>
public sealed class ChatAttachmentStorageService : IChatAttachmentStorageService
{
    public const long MaxUploadBytes = 25L * 1024L * 1024L;
    private readonly string _rootPath;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _deleteLocks = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public ChatAttachmentStorageService(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configuredPath = configuration["ChatAttachments:StoragePath"];
        _rootPath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "ChatAttachments")
            : Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(environment.ContentRootPath, configuredPath);
    }

    public async Task<ChatAttachmentStorageRecord> SaveAsync(
        string meetingId,
        string chatRoomId,
        string fileName,
        string contentType,
        string uploadedById,
        string uploadedByName,
        long expectedSize,
        Stream source,
        CancellationToken cancellationToken = default)
    {
        if (expectedSize <= 0 || expectedSize > MaxUploadBytes)
            throw new InvalidDataException("Attachments must be between 1 byte and 25 MB.");

        var folder = GetChatFolder(meetingId, chatRoomId);
        Directory.CreateDirectory(folder);

        var id = Guid.NewGuid().ToString("N");
        var binaryPath = Path.Combine(folder, id + ".bin");
        var temporaryMetadataPath = Path.Combine(folder, id + ".meta.json.tmp");
        var metadataPath = Path.Combine(folder, id + ".meta.json");

        long copiedBytes = 0;
        try
        {
            await using (var destination = new FileStream(
                binaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    copiedBytes += read;
                    if (copiedBytes > MaxUploadBytes || copiedBytes > expectedSize)
                        throw new InvalidDataException("The uploaded file exceeded its permitted size.");

                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                await destination.FlushAsync(cancellationToken);
            }

            if (copiedBytes != expectedSize)
                throw new InvalidDataException("The uploaded file size did not match the authorized upload size.");

            var record = new ChatAttachmentStorageRecord
            {
                Id = id,
                MeetingId = meetingId,
                ChatRoomId = chatRoomId,
                FileName = NormalizeFileName(fileName),
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                SizeBytes = copiedBytes,
                UploadedById = uploadedById,
                UploadedByName = uploadedByName,
                UploadedAtUtc = DateTimeOffset.UtcNow
            };

            await using (var metadataStream = new FileStream(
                temporaryMetadataPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(metadataStream, record, JsonOptions, cancellationToken);
                await metadataStream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryMetadataPath, metadataPath);
            return record;
        }
        catch
        {
            TryDelete(binaryPath);
            TryDelete(temporaryMetadataPath);
            TryDelete(metadataPath);
            throw;
        }
    }

    public async Task<IReadOnlyList<ChatAttachmentStorageRecord>> ListAsync(
        string meetingId,
        string chatRoomId,
        CancellationToken cancellationToken = default)
    {
        var folder = GetChatFolder(meetingId, chatRoomId);
        if (!Directory.Exists(folder)) return Array.Empty<ChatAttachmentStorageRecord>();

        var records = new List<ChatAttachmentStorageRecord>();
        foreach (var metadataPath in Directory.EnumerateFiles(folder, "*.meta.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var stream = new FileStream(metadataPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
                var record = await JsonSerializer.DeserializeAsync<ChatAttachmentStorageRecord>(stream, JsonOptions, cancellationToken);
                if (record is not null &&
                    IsAttachmentIdValid(record.Id) &&
                    string.Equals(record.MeetingId, meetingId, StringComparison.Ordinal) &&
                    string.Equals(record.ChatRoomId, chatRoomId, StringComparison.Ordinal) &&
                    File.Exists(Path.Combine(folder, record.Id + ".bin")))
                {
                    records.Add(record);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // Ignore incomplete/corrupt metadata entries; other attachments remain available.
            }
        }

        return records.OrderByDescending(x => x.UploadedAtUtc).ToArray();
    }

    public async Task<ChatAttachmentStorageRecord?> GetAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        CancellationToken cancellationToken = default)
    {
        if (!IsAttachmentIdValid(attachmentId)) return null;
        var metadataPath = Path.Combine(GetChatFolder(meetingId, chatRoomId), attachmentId + ".meta.json");
        if (!File.Exists(metadataPath)) return null;

        try
        {
            await using var stream = new FileStream(metadataPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            var record = await JsonSerializer.DeserializeAsync<ChatAttachmentStorageRecord>(stream, JsonOptions, cancellationToken);
            if (record is null ||
                !string.Equals(record.MeetingId, meetingId, StringComparison.Ordinal) ||
                !string.Equals(record.ChatRoomId, chatRoomId, StringComparison.Ordinal) ||
                !string.Equals(record.Id, attachmentId, StringComparison.Ordinal))
            {
                return null;
            }

            return record;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public Task<Stream?> OpenReadAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsAttachmentIdValid(attachmentId)) return Task.FromResult<Stream?>(null);
        var path = Path.Combine(GetChatFolder(meetingId, chatRoomId), attachmentId + ".bin");
        if (!File.Exists(path)) return Task.FromResult<Stream?>(null);

        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult<Stream?>(stream);
    }

    public async Task<bool> DeleteAsync(
        string meetingId,
        string chatRoomId,
        string attachmentId,
        string uploadedById,
        CancellationToken cancellationToken = default)
    {
        if (!IsAttachmentIdValid(attachmentId) || string.IsNullOrWhiteSpace(uploadedById))
            return false;

        var folder = GetChatFolder(meetingId, chatRoomId);
        var metadataPath = Path.Combine(folder, attachmentId + ".meta.json");
        var binaryPath = Path.Combine(folder, attachmentId + ".bin");
        var gate = _deleteLocks.GetOrAdd(metadataPath, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var record = await GetAsync(meetingId, chatRoomId, attachmentId, cancellationToken);
            if (record is null ||
                !string.Equals(record.UploadedById, uploadedById, StringComparison.Ordinal) ||
                !File.Exists(binaryPath) || !File.Exists(metadataPath))
            {
                return false;
            }

            // Remove the payload first. If the file is in use or cannot be deleted,
            // keep its metadata so it remains visible and can be retried later.
            File.Delete(binaryPath);
            if (File.Exists(binaryPath))
                return false;

            // Metadata cleanup is best-effort: ListAsync also verifies the binary exists,
            // so a leftover metadata file cannot make a deleted attachment downloadable.
            try
            {
                File.Delete(metadataPath);
            }
            catch (IOException)
            {
                // The payload is gone; stale metadata is ignored by ListAsync.
            }
            catch (UnauthorizedAccessException)
            {
                // The payload is gone; stale metadata is ignored by ListAsync.
            }

            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    private string GetChatFolder(string meetingId, string chatRoomId)
    {
        if (string.IsNullOrWhiteSpace(meetingId) || string.IsNullOrWhiteSpace(chatRoomId))
            throw new ArgumentException("Meeting ID and chat-room ID are required.");

        return Path.Combine(_rootPath, SafePathSegment(meetingId), SafePathSegment(chatRoomId));
    }

    private static string SafePathSegment(string value)
    {
        if (value.Length <= 128 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
            return value;

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static bool IsAttachmentIdValid(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length == 32 && value.All(Uri.IsHexDigit);

    private static string NormalizeFileName(string value)
    {
        var name = Path.GetFileName((value ?? string.Empty).Replace('\\', '/'));
        var safe = new string(name.Where(c => !char.IsControl(c)).Take(160).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(safe) ? "attachment" : safe;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup after a failed upload.
        }
    }
}
