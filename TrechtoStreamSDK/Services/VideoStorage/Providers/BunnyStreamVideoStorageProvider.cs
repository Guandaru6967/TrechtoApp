using System.Net;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TrechtoStreamingSDK.Services;

namespace TrechtoStreamingSDK.Services.VideoStorage.Providers;

/// <summary>
/// Bunny Stream provider. MediaRecorder chunks are durably spooled to disk while
/// recording is active. Once the recording is complete, the known-length file is
/// uploaded with TUS; HEAD is used before retries to recover Bunny's acknowledged
/// offset, so a transient network failure never restarts the entire upload.
/// </summary>
public sealed class BunnyStreamVideoStorageProvider : IVideoStorageProvider, IRecorderEpochAwareVideoStorageProvider
{
    private const string TusEndpoint = "https://video.bunnycdn.com/tusupload";
    private const string TusVersion = "1.0.0";
    private const int TusChunkSize = 8 * 1024 * 1024;
    // Different RecordSession instances can refer to the same on-disk recording after
    // recovery. Serialize manifest generations by canonical path, not by session object.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ManifestWriteGates =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<BunnyStreamVideoStorageProvider> _logger;
    private readonly string _spoolRoot;
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public BunnyStreamVideoStorageProvider(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<BunnyStreamVideoStorageProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
        var configuredSpoolPath = configuration["BunnyStream:SpoolPath"];
        var spoolPath = string.IsNullOrWhiteSpace(configuredSpoolPath)
            ? Path.Combine(AppContext.BaseDirectory, "App_Data", "BunnyStreamSpool")
            : configuredSpoolPath.Trim();
        // Relative spool paths must be stable under systemd as well as Windows services;
        // never resolve them against a process working directory that may vary by host.
        _spoolRoot = Path.GetFullPath(spoolPath, AppContext.BaseDirectory);
        Directory.CreateDirectory(_spoolRoot);
    }

    public string Name => "BunnyStream";

    public async Task<VideoUploadTarget> CreateRecordingAsync(string recordingId, string title, CancellationToken cancellationToken = default)
    {
        var (libraryId, apiKey) = GetCredentials();
        var client = _httpClientFactory.CreateClient("BunnyStream");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://video.bunnycdn.com/library/{Uri.EscapeDataString(libraryId)}/videos");
        request.Headers.TryAddWithoutValidation("AccessKey", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(JsonSerializer.Serialize(new { title }), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Bunny Stream could not create a video ({(int)response.StatusCode}): {responseBody}");

        var video = JsonSerializer.Deserialize<BunnyCreateVideoResponse>(responseBody, _jsonOptions);
        if (video is null || string.IsNullOrWhiteSpace(video.Guid))
            throw new InvalidOperationException("Bunny Stream returned a successful response without a video GUID.");

        var embedUrl = BuildEmbedUrl(libraryId, video.Guid);
        var spoolPath = GetSpoolPath(recordingId);
        return new VideoUploadTarget
        {
            Provider = Name,
            VideoId = video.Guid,
            LibraryId = libraryId,
            UploadId = video.Guid,
            AssetId = video.Guid,
            PlaybackId = video.Guid,
            PlaybackUrl = embedUrl,
            UploadUrl = string.Empty,
            SpoolFilePath = spoolPath
        };
    }

    public async Task InitializeSessionAsync(RecordSession session, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(session.BunnyVideoId) || string.IsNullOrWhiteSpace(session.SpoolFilePath))
            throw new InvalidOperationException("Bunny recording session is missing its video ID or spool file path.");

        Directory.CreateDirectory(_spoolRoot);
        if (string.IsNullOrWhiteSpace(session.BunnyRecorderEpochId))
            session.BunnyRecorderEpochId = Guid.NewGuid().ToString("N");
        if (!File.Exists(session.SpoolFilePath))
        {
            await using var file = new FileStream(session.SpoolFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, useAsync: true);
            await file.FlushAsync(cancellationToken);
        }
        await SaveSessionStateAsync(session, cancellationToken);
    }

    public async Task BeginRecorderEpochAsync(RecordSession session, string recorderEpochId, CancellationToken cancellationToken = default)
    {
        if (session is null) throw new ArgumentNullException(nameof(session));
        if (string.IsNullOrWhiteSpace(recorderEpochId)) return;

        await session.StorageGate.WaitAsync(cancellationToken);
        try
        {
            if (string.Equals(session.BunnyRecorderEpochId, recorderEpochId, StringComparison.Ordinal))
                return; // Idempotent when the same page retries its resume/start request.

            if (!string.IsNullOrWhiteSpace(session.BunnyRecorderEpochId) && session.BunnyCurrentSegmentLength > 0)
            {
                if (session.BunnySegmentIndex >= 10000)
                    throw new InvalidOperationException($"Bunny recording {session.RecordingId} has reached the maximum supported segment count.");

                session.BunnySegmentIndex++;
                session.BunnyCurrentSegmentLength = 0;

                // Create the next segment immediately. A user may resume and stop again
                // before the first dataavailable event; the manifest must still describe
                // a valid, empty final segment in that case.
                var nextSegmentPath = GetSegmentPath(session, session.BunnySegmentIndex);
                Directory.CreateDirectory(Path.GetDirectoryName(nextSegmentPath)!);
                await using (var segment = new FileStream(nextSegmentPath, FileMode.OpenOrCreate, FileAccess.Write,
                    FileShare.Read, 4096, useAsync: true))
                {
                    await segment.FlushAsync(cancellationToken);
                    segment.Flush(flushToDisk: true);
                }
            }

            session.BunnyRecorderEpochId = recorderEpochId;
            await SaveManifestUnsafeAsync(session, cancellationToken);
        }
        finally
        {
            session.StorageGate.Release();
        }
    }

    public async Task<bool> AppendChunkAsync(RecordSession session, byte[] data, bool isFinalChunk, CancellationToken cancellationToken = default)
    {
        if (data.Length == 0) return true;
        await session.StorageGate.WaitAsync(cancellationToken);
        try
        {
            if (string.IsNullOrWhiteSpace(session.SpoolFilePath))
                throw new InvalidOperationException("Bunny recording spool path is missing.");

            var segmentPath = GetSegmentPath(session, session.BunnySegmentIndex);
            Directory.CreateDirectory(Path.GetDirectoryName(segmentPath)!);
            var committedTotalLength = session.SpoolLength;
            var committedSegmentLength = session.BunnyCurrentSegmentLength;

            // Compatibility for a session created by an earlier build and not yet
            // recovered through the current manifest migration path.
            if (session.BunnySegmentIndex == 0 && committedSegmentLength == 0 && committedTotalLength > 0)
                committedSegmentLength = committedTotalLength;

            await using var file = new FileStream(segmentPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 1024 * 1024, useAsync: true);
            if (file.Length < committedSegmentLength)
                throw new InvalidDataException($"Bunny spool segment is shorter than its last committed manifest length ({file.Length} < {committedSegmentLength}).");
            if (file.Length > committedSegmentLength)
            {
                // Recover an uncommitted tail left by a failed append/manifest commit.
                file.SetLength(committedSegmentLength);
                file.Flush(flushToDisk: true);
            }

            file.Position = committedSegmentLength;
            try
            {
                await file.WriteAsync(data, cancellationToken);
                await file.FlushAsync(cancellationToken);
                file.Flush(flushToDisk: true);

                session.SpoolLength = checked(committedTotalLength + data.LongLength);
                session.BunnyCurrentSegmentLength = checked(committedSegmentLength + data.LongLength);

                // Commit the total byte count, current segment position and LastChunkId
                // together. On failure roll back only the current segment's uncommitted tail.
                try
                {
                    await SaveManifestUnsafeAsync(session, cancellationToken);
                }
                catch
                {
                    try
                    {
                        file.SetLength(committedSegmentLength);
                        file.Flush(flushToDisk: true);
                    }
                    finally
                    {
                        session.SpoolLength = committedTotalLength;
                        session.BunnyCurrentSegmentLength = committedSegmentLength;
                    }
                    throw;
                }
                return true;
            }
            catch
            {
                try
                {
                    file.SetLength(committedSegmentLength);
                    file.Flush(flushToDisk: true);
                    session.SpoolLength = committedTotalLength;
                    session.BunnyCurrentSegmentLength = committedSegmentLength;
                }
                catch (Exception rollbackException)
                {
                    _logger.LogError(rollbackException, "Could not roll back a partial Bunny spool write for video {VideoId}.", session.BunnyVideoId);
                }
                throw;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not persist recording chunk for Bunny video {VideoId}.", session.BunnyVideoId);
            return false;
        }
        finally
        {
            session.StorageGate.Release();
        }
    }

    public async Task<bool> CompleteAsync(RecordSession session, CancellationToken cancellationToken = default)
    {
        await session.StorageGate.WaitAsync(cancellationToken);
        try
        {
            if (session.ProviderFinalizationBlocked)
                return false;

            if (string.IsNullOrWhiteSpace(session.SpoolFilePath) || !File.Exists(session.SpoolFilePath))
                throw new BunnyPermanentMediaException(
                    "Bunny recording spool file is missing. The manifest and any remaining segment files have been retained.",
                    new FileNotFoundException("Bunny recording spool file was not found.", session.SpoolFilePath));

            if (session.TusUploadComplete) return true;

            // Older builds could persist a root-relative Bunny Location header as a
            // file:// URI because UriKind.Absolute treats local paths as file URIs.
            // Repair the known /tusupload/... form without losing its resumable offset;
            // discard any other non-HTTP endpoint and create a fresh TUS resource.
            if (!string.IsNullOrWhiteSpace(session.TusUploadUrl))
            {
                try
                {
                    var normalizedTusUrl = NormalizeTusUploadUrl(session.TusUploadUrl);
                    if (!string.Equals(normalizedTusUrl, session.TusUploadUrl, StringComparison.Ordinal))
                    {
                        session.TusUploadUrl = normalizedTusUrl;
                        await SaveManifestUnsafeAsync(session, cancellationToken);
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or UriFormatException)
                {
                    _logger.LogWarning(ex,
                        "Recording {RecordingId} has an invalid persisted Bunny TUS URL. The upload resource will be recreated for the same Bunny video; local recording data will be retained.",
                        session.RecordingId);
                    session.TusUploadUrl = string.Empty;
                    session.TusAuthorizationExpire = 0;
                    session.TusUploadOffset = 0;
                    session.TusUploadComplete = false;
                    await SaveManifestUnsafeAsync(session, cancellationToken);
                }
            }

            var segmentPaths = GetRecordingSegmentPaths(session);
            long spoolLength = 0;
            foreach (var segmentPath in segmentPaths)
            {
                if (!File.Exists(segmentPath))
                    throw new BunnyPermanentMediaException(
                        $"A committed Bunny recording segment is missing: {segmentPath}. The manifest and remaining segments have been retained.",
                        new FileNotFoundException("A committed Bunny recording segment was not found.", segmentPath));
                spoolLength = checked(spoolLength + new FileInfo(segmentPath).Length);
            }

            // Only the current segment can contain an uncommitted tail. Keep the manifest's
            // acknowledged bytes authoritative, just as AppendChunkAsync does on retry.
            if (spoolLength > session.SpoolLength)
            {
                var excess = spoolLength - session.SpoolLength;
                var currentSegmentPath = segmentPaths[^1];
                var currentLength = new FileInfo(currentSegmentPath).Length;
                if (excess > currentLength)
                    throw new InvalidDataException("Bunny spool contains an unexpected uncommitted segment tail.");
                await using var repairFile = new FileStream(currentSegmentPath, FileMode.Open, FileAccess.Write, FileShare.Read, 4096, useAsync: true);
                repairFile.SetLength(currentLength - excess);
                repairFile.Flush(flushToDisk: true);
                spoolLength = session.SpoolLength;
            }
            else if (spoolLength < session.SpoolLength)
            {
                throw new InvalidDataException($"Bunny spool segments are shorter than their committed manifest length ({spoolLength} < {session.SpoolLength}).");
            }

            session.BunnyCurrentSegmentLength = new FileInfo(segmentPaths[^1]).Length;
            if (spoolLength <= 0)
                throw new BunnyPermanentMediaException("Bunny recording has no persisted media bytes. The original spool and manifest have been retained; automatic retries have been stopped.");

            string uploadPath;
            try
            {
                uploadPath = await PrepareUploadSourceAsync(session, cancellationToken);
            }
            catch (BunnyPermanentMediaException)
            {
                throw;
            }
            catch (InvalidDataException ex)
            {
                throw new BunnyPermanentMediaException("The persisted Bunny recording segments or prepared upload metadata are inconsistent. The original spool has been retained for recovery.", ex);
            }

            var uploadInfo = new FileInfo(uploadPath);
            if (!uploadInfo.Exists || uploadInfo.Length <= 0)
                throw new BunnyPermanentMediaException($"The prepared Bunny upload file is missing or empty: {uploadPath}. The original spool has been retained.");
            var uploadLength = uploadInfo.Length;
            var contentType = string.IsNullOrWhiteSpace(session.PreparedUploadContentType)
                ? "video/webm"
                : session.PreparedUploadContentType;

            if (string.IsNullOrWhiteSpace(session.TusUploadUrl))
            {
                var created = await CreateTusUploadAsync(session, uploadLength, contentType, cancellationToken);
                if (!created) return false;
            }

            var (libraryId, apiKey) = GetCredentials();
            var expiration = session.TusAuthorizationExpire;
            if (expiration <= DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds())
            {
                expiration = DateTimeOffset.UtcNow.AddHours(GetUploadExpirationHours()).ToUnixTimeSeconds();
                session.TusAuthorizationExpire = expiration;
                await SaveManifestUnsafeAsync(session, cancellationToken);
            }
            var signature = CreateTusSignature(libraryId, apiKey, expiration, session.BunnyVideoId);
            var client = _httpClientFactory.CreateClient("BunnyStream");

            using var head = new HttpRequestMessage(HttpMethod.Head, session.TusUploadUrl);
            AddTusAuthorizationHeaders(head, libraryId, session.BunnyVideoId, expiration, signature);
            using var headResponse = await client.SendAsync(head, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!headResponse.IsSuccessStatusCode)
            {
                var body = await headResponse.Content.ReadAsStringAsync(cancellationToken);
                if (headResponse.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    _logger.LogWarning("Bunny TUS resource for video {VideoId} is no longer available ({Status}); recreating the upload resource for the same video.", session.BunnyVideoId, (int)headResponse.StatusCode);
                    session.TusUploadUrl = string.Empty;
                    session.TusAuthorizationExpire = 0;
                    session.TusUploadOffset = 0;
                    if (!await CreateTusUploadAsync(session, uploadLength, contentType, cancellationToken))
                    {
                        session.NextProviderRetryAtUtc = DateTime.UtcNow.AddSeconds(15);
                        await SaveManifestUnsafeAsync(session, cancellationToken);
                        return false;
                    }
                    expiration = session.TusAuthorizationExpire;
                    signature = CreateTusSignature(libraryId, apiKey, expiration, session.BunnyVideoId);
                }
                else
                {
                    _logger.LogWarning("Bunny TUS HEAD failed for video {VideoId}: {Status} {Body}", session.BunnyVideoId, (int)headResponse.StatusCode, body);
                    return false;
                }
            }

            long offset;
            if (headResponse.IsSuccessStatusCode)
            {
                if (!headResponse.Headers.TryGetValues("Upload-Offset", out var offsetValues) ||
                    !long.TryParse(offsetValues.FirstOrDefault(), out offset) || offset < 0 || offset > uploadLength)
                {
                    _logger.LogWarning("Bunny returned an invalid TUS upload offset for video {VideoId}.", session.BunnyVideoId);
                    return false;
                }
            }
            else
            {
                offset = 0;
            }

            session.TusUploadOffset = offset;
            session.NextProviderRetryAtUtc = null;
            await SaveManifestUnsafeAsync(session, cancellationToken);

            await using var file = new FileStream(uploadPath, FileMode.Open, FileAccess.Read, FileShare.Read, TusChunkSize, useAsync: true);
            file.Position = offset;
            var buffer = new byte[TusChunkSize];
            while (file.Position < file.Length)
            {
                var read = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, file.Length - file.Position)), cancellationToken);
                if (read <= 0) break;

                using var patch = new HttpRequestMessage(new HttpMethod("PATCH"), session.TusUploadUrl);
                AddTusAuthorizationHeaders(patch, libraryId, session.BunnyVideoId, expiration, signature);
                patch.Headers.TryAddWithoutValidation("Upload-Offset", offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var content = new ByteArrayContent(buffer, 0, read);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/offset+octet-stream");
                patch.Content = content;

                using var patchResponse = await client.SendAsync(patch, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!patchResponse.IsSuccessStatusCode)
                {
                    var body = await patchResponse.Content.ReadAsStringAsync(cancellationToken);
                    _logger.LogWarning("Bunny TUS PATCH failed for video {VideoId} at offset {Offset}: {Status} {Body}", session.BunnyVideoId, offset, (int)patchResponse.StatusCode, body);
                    return false;
                }

                if (!patchResponse.Headers.TryGetValues("Upload-Offset", out var newOffsets) ||
                    !long.TryParse(newOffsets.FirstOrDefault(), out var acknowledgedOffset) ||
                    acknowledgedOffset != offset + read)
                {
                    _logger.LogWarning("Bunny returned an invalid TUS acknowledgement for video {VideoId}; the next retry will query HEAD.", session.BunnyVideoId);
                    return false;
                }

                offset = acknowledgedOffset;
                session.TusUploadOffset = offset;
                await SaveManifestUnsafeAsync(session, cancellationToken);
            }

            if (session.TusUploadOffset < uploadLength)
                return false;

            session.TusUploadComplete = true;
            await SaveManifestUnsafeAsync(session, cancellationToken);
            return true;
        }
        catch (BunnyPermanentMediaException ex)
        {
            session.ProviderFinalizationBlocked = true;
            session.ProviderFinalizationError = ex.Message;
            session.ProviderFinalizationBlockedAtUtc = DateTime.UtcNow;
            session.NextProviderRetryAtUtc = null;

            try
            {
                await SaveManifestUnsafeAsync(session, CancellationToken.None);
            }
            catch (Exception manifestException)
            {
                _logger.LogError(manifestException,
                    "Could not persist the blocked-finalization state for recording {RecordingId}. The local spool has been retained.",
                    session.RecordingId);
            }

            _logger.LogError(ex,
                "Bunny recording {RecordingId} cannot currently be finalized because its local media is invalid or empty. Automatic retries are stopped and the spool is retained; the meeting service will continue processing other meetings.",
                session.RecordingId);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex,
                "Bunny finalization attempt failed for recording {RecordingId}. Retryable provider/network failures will be retried; invalid or empty media is recorded as blocked and is not retried indefinitely.",
                session.RecordingId);
            return false;
        }
        finally
        {
            session.StorageGate.Release();
        }
    }

    private async Task<string> PrepareUploadSourceAsync(RecordSession session, CancellationToken cancellationToken)
    {
        // The spool directory can be removed by deployment/maintenance tooling while the
        // process is running. Recreate it before writing concat metadata or launching FFmpeg.
        Directory.CreateDirectory(_spoolRoot);
        var preparedPath = GetPreparedUploadPath(session.RecordingId);

        // A page refresh creates a new MediaRecorder and therefore a new WebM container.
        // The first epoch can legitimately be empty; never feed an empty primary file to
        // FFmpeg when a later recorder segment contains the actual media.
        var segmentPaths = GetRecordingSegmentPaths(session)
            .Where(path => File.Exists(path) && new FileInfo(path).Length > 0)
            .ToArray();
        if (segmentPaths.Length == 0)
            throw new BunnyPermanentMediaException(
                $"Bunny recording {session.RecordingId} contains no non-empty media segment. The original spool and manifest have been retained.");

        var hasMultipleRecorderSegments = segmentPaths.Length > 1;

        // Older manifests may point at a fixed-length TUS resource created by a previous
        // provider version. Its source cannot be changed after creation. Continue only when
        // the original one-segment source is exactly the file represented by that resource.
        if (!string.IsNullOrWhiteSpace(session.TusUploadUrl) && session.PreparedUploadLength <= 0)
        {
            if (hasMultipleRecorderSegments)
                throw new BunnyPermanentMediaException(
                    "A legacy fixed-length Bunny TUS upload cannot be changed to include multiple recorder segments. The original segments have been retained.");
            if (!string.Equals(Path.GetFullPath(segmentPaths[0]), Path.GetFullPath(session.SpoolFilePath),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new BunnyPermanentMediaException(
                    "A legacy fixed-length Bunny TUS upload references the original spool, but the only non-empty media is in a later recorder segment. The original segments have been retained.");
            session.PreparedUploadContentType = "video/webm";
            return segmentPaths[0];
        }

        // Once a TUS resource has been created, its Upload-Length and content bytes must
        // remain stable. Reuse the already prepared file rather than rebuilding it.
        if (session.PreparedUploadLength > 0 && File.Exists(preparedPath) &&
            new FileInfo(preparedPath).Length == session.PreparedUploadLength)
        {
            session.PreparedUploadContentType = "video/x-matroska";
            return preparedPath;
        }

        if (session.PreparedUploadLength > 0 && !string.IsNullOrWhiteSpace(session.TusUploadUrl))
            throw new InvalidDataException(
                "The prepared file for an existing Bunny TUS upload is missing or its size changed; refusing to send different bytes to the fixed-length upload resource.");

        var transcodeAudio = _configuration.GetValue<bool?>("BunnyStream:TranscodeAudioToAac") ?? true;
        var temporaryPath = GetPreparedUploadTemporaryPath(session.RecordingId);
        string? concatManifestPath = null;
        try
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);

            // When there are multiple recorder epochs, feed only non-empty WebM segments to
            // the concat demuxer. Paths are absolute and escaped for FFmpeg's concat syntax.
            if (hasMultipleRecorderSegments)
            {
                concatManifestPath = GetConcatManifestPath(session.RecordingId);
                var concat = new StringBuilder("ffconcat version 1.0").AppendLine();
                foreach (var segmentPath in segmentPaths)
                    concat.Append("file '").Append(EscapeFfconcatPath(segmentPath)).AppendLine("'");
                await File.WriteAllTextAsync(concatManifestPath, concat.ToString(), new UTF8Encoding(false), cancellationToken);
            }

            string ffmpegPath;
            try
            {
                ffmpegPath = ResolveFfmpegExecutable();
            }
            catch (FileNotFoundException ex)
            {
                throw new BunnyPermanentMediaException(
                    "FFmpeg is not installed or BunnyStream:FFmpegPath does not resolve to an executable. The recording spool has been retained; install FFmpeg or correct the setting before retrying.", ex);
            }

            var inputPath = segmentPaths[0];
            var normalAttempt = await RunFfmpegAttemptAsync(
                ffmpegPath, inputPath, concatManifestPath, hasMultipleRecorderSegments,
                temporaryPath, recoveryMode: false, transcodeAudio: transcodeAudio, cancellationToken: cancellationToken);

            var normalOutputExists = File.Exists(temporaryPath) && new FileInfo(temporaryPath).Length > 0;
            var mediaDamageDetected = LooksLikeInvalidWebMedia(normalAttempt.StandardError);
            var normalAttemptSucceeded = normalAttempt.ExitCode == 0 && normalOutputExists && !mediaDamageDetected;

            if (!normalAttemptSucceeded)
            {
                // The first pass is deliberately fast (stream-copy video, with the
                // configured audio handling). If WebM/Opus/VP9 packets are truncated or
                // malformed, discard damaged packets and decode/re-encode the surviving
                // media. This salvages valid parts instead of immediately blocking them.
                _logger.LogWarning(
                    "FFmpeg's normal preparation pass could not cleanly prepare recording {RecordingId} (exit {ExitCode}); attempting error-resilient media recovery. Diagnostics: {Diagnostics}",
                    session.RecordingId, normalAttempt.ExitCode, normalAttempt.StandardError);

                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }

                var recoveryAttempt = await RunFfmpegAttemptAsync(
                    ffmpegPath, inputPath, concatManifestPath, hasMultipleRecorderSegments,
                    temporaryPath, recoveryMode: true, transcodeAudio: true, cancellationToken: cancellationToken);
                var recoveredOutputExists = File.Exists(temporaryPath) && new FileInfo(temporaryPath).Length > 0;

                if (recoveryAttempt.ExitCode != 0 || !recoveredOutputExists)
                {
                    var recoveryDetails = string.IsNullOrWhiteSpace(recoveryAttempt.StandardError)
                        ? "FFmpeg did not produce a usable output file."
                        : recoveryAttempt.StandardError;
                    throw new BunnyPermanentMediaException(
                        $"FFmpeg could not recover the persisted Bunny recording. Normal pass exit {normalAttempt.ExitCode}: {normalAttempt.StandardError} Recovery pass exit {recoveryAttempt.ExitCode}: {recoveryDetails} The original WebM segments and manifest have been retained; automatic retries have been stopped.");
                }

                _logger.LogWarning(
                    "FFmpeg recovered recording {RecordingId} by discarding damaged packets and re-encoding the remaining video/audio. Original spool segments were retained until Bunny acknowledges the upload.",
                    session.RecordingId);
            }

            if (!File.Exists(temporaryPath) || new FileInfo(temporaryPath).Length <= 0)
                throw new BunnyPermanentMediaException(
                    $"FFmpeg did not produce a non-empty upload file for recording {session.RecordingId}. The original spool and manifest have been retained.");

            File.Move(temporaryPath, preparedPath, overwrite: true);
            session.PreparedUploadLength = new FileInfo(preparedPath).Length;
            session.PreparedUploadContentType = "video/x-matroska";
            await SaveManifestUnsafeAsync(session, cancellationToken);
            return preparedPath;
        }
        catch (BunnyPermanentMediaException)
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
            throw new BunnyPermanentMediaException(
                $"Bunny recording {session.RecordingId} could not be prepared from its persisted media or FFmpeg could not access the required files/executable. The source segments and manifest have been retained.", ex);
        }
        catch
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch { }
            throw;
        }
        finally
        {
            if (concatManifestPath is not null)
            {
                try { if (File.Exists(concatManifestPath)) File.Delete(concatManifestPath); } catch { }
            }
        }
    }

    private async Task<FfmpegAttemptResult> RunFfmpegAttemptAsync(
        string ffmpegPath,
        string inputPath,
        string? concatManifestPath,
        bool hasMultipleRecorderSegments,
        string outputPath,
        bool recoveryMode,
        bool transcodeAudio,
        CancellationToken cancellationToken)
    {
        if (File.Exists(outputPath)) File.Delete(outputPath);

        var processWorkingDirectory = Directory.Exists(AppContext.BaseDirectory)
            ? AppContext.BaseDirectory
            : Path.GetTempPath();
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = processWorkingDirectory
        };

        startInfo.ArgumentList.Add("-hide_banner");
        startInfo.ArgumentList.Add("-loglevel");
        startInfo.ArgumentList.Add("warning");
        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-fflags");
        startInfo.ArgumentList.Add(recoveryMode ? "+genpts+discardcorrupt" : "+genpts");
        if (recoveryMode)
        {
            // Input option: ignore decoder-detected packet errors where possible, while
            // discardcorrupt prevents damaged packets from reaching the muxer.
            startInfo.ArgumentList.Add("-err_detect");
            startInfo.ArgumentList.Add("ignore_err");
        }

        if (hasMultipleRecorderSegments)
        {
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add("concat");
            startInfo.ArgumentList.Add("-safe");
            startInfo.ArgumentList.Add("0");
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(concatManifestPath!);
        }
        else
        {
            startInfo.ArgumentList.Add("-i");
            startInfo.ArgumentList.Add(Path.GetFullPath(inputPath));
        }

        startInfo.ArgumentList.Add("-map");
        startInfo.ArgumentList.Add("0:v:0?");
        startInfo.ArgumentList.Add("-map");
        startInfo.ArgumentList.Add("0:a:0?");

        if (recoveryMode)
        {
            // VP9 superframe and Opus packet corruption cannot safely be stream-copied.
            // Decode what remains and write a broadly supported H.264/AAC Matroska file.
            startInfo.ArgumentList.Add("-c:v");
            startInfo.ArgumentList.Add("libx264");
            startInfo.ArgumentList.Add("-preset");
            startInfo.ArgumentList.Add("veryfast");
            startInfo.ArgumentList.Add("-crf");
            startInfo.ArgumentList.Add("23");
            startInfo.ArgumentList.Add("-pix_fmt");
            startInfo.ArgumentList.Add("yuv420p");
            startInfo.ArgumentList.Add("-c:a");
            startInfo.ArgumentList.Add("aac");
            startInfo.ArgumentList.Add("-b:a");
            startInfo.ArgumentList.Add("160k");
            startInfo.ArgumentList.Add("-ac");
            startInfo.ArgumentList.Add("2");
        }
        else
        {
            startInfo.ArgumentList.Add("-c:v");
            startInfo.ArgumentList.Add("copy");
            startInfo.ArgumentList.Add("-c:a");
            startInfo.ArgumentList.Add(transcodeAudio ? "aac" : "copy");
            if (transcodeAudio)
            {
                startInfo.ArgumentList.Add("-b:a");
                startInfo.ArgumentList.Add("192k");
                startInfo.ArgumentList.Add("-ac");
                startInfo.ArgumentList.Add("2");
            }
        }

        startInfo.ArgumentList.Add("-max_muxing_queue_size");
        startInfo.ArgumentList.Add("4096");
        startInfo.ArgumentList.Add("-avoid_negative_ts");
        startInfo.ArgumentList.Add("make_zero");
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("matroska");
        startInfo.ArgumentList.Add(Path.GetFullPath(outputPath));

        using var process = Process.Start(startInfo) ?? throw new BunnyPermanentMediaException(
            $"FFmpeg could not be started using '{ffmpegPath}'. Check the executable and the service account permissions.");
        var stderrTask = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            try { await process.WaitForExitAsync(CancellationToken.None); } catch { }
            throw;
        }

        return new FfmpegAttemptResult(process.ExitCode, await stderrTask);
    }

    private sealed record FfmpegAttemptResult(int ExitCode, string StandardError);

    public async Task SaveSessionStateAsync(RecordSession session, CancellationToken cancellationToken = default)
    {
        await session.StorageGate.WaitAsync(cancellationToken);
        try { await SaveManifestUnsafeAsync(session, cancellationToken); }
        finally { session.StorageGate.Release(); }
    }

    public async Task<VideoAssetStatus?> GetAssetStatusAsync(string videoId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return null;
        var (libraryId, apiKey) = GetCredentials();
        var client = _httpClientFactory.CreateClient("BunnyStream");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://video.bunnycdn.com/library/{Uri.EscapeDataString(libraryId)}/videos/{Uri.EscapeDataString(videoId)}");
        request.Headers.TryAddWithoutValidation("AccessKey", apiKey);
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("Bunny status lookup failed for video {VideoId}: {Status} {Body}", videoId, (int)response.StatusCode, body);
            return null;
        }

        var bodyJson = await response.Content.ReadAsStringAsync(cancellationToken);
        var result = JsonSerializer.Deserialize<BunnyVideoDetails>(bodyJson, _jsonOptions);
        if (result is null) return null;
        // Bunny status 3 means encoding is finished; 4 means at least one
        // resolution is already finished and playable.
        return new VideoAssetStatus
        {
            StatusCode = result.Status,
            IsReady = result.Status is 3 or 4,
            IsFailed = result.Status is 5 or 8,
            DurationSeconds = result.Length,
            ThumbnailUrl = result.ThumbnailUrl ?? string.Empty
        };
    }

    public async Task DeleteAsync(string videoId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return;
        var (libraryId, apiKey) = GetCredentials();
        var client = _httpClientFactory.CreateClient("BunnyStream");
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://video.bunnycdn.com/library/{Uri.EscapeDataString(libraryId)}/videos/{Uri.EscapeDataString(videoId)}");
        request.Headers.TryAddWithoutValidation("AccessKey", apiKey);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task CleanupSessionAsync(RecordSession session, CancellationToken cancellationToken = default)
    {
        await session.StorageGate.WaitAsync(cancellationToken);
        try
        {
            // Cleanup is best-effort after Bunny has acknowledged the upload. A scanner
            // or indexer holding a spool file must not keep the completed session alive.
            if (!string.IsNullOrWhiteSpace(session.SpoolFilePath))
                TryDeleteSpoolFile(session.SpoolFilePath);
            foreach (var segmentPath in Directory.EnumerateFiles(_spoolRoot, $"{session.RecordingId}.segment-*.webm", SearchOption.TopDirectoryOnly))
                TryDeleteSpoolFile(segmentPath);

            TryDeleteSpoolFile(GetPreparedUploadPath(session.RecordingId));
            TryDeleteSpoolFile(GetPreparedUploadTemporaryPath(session.RecordingId));
            TryDeleteSpoolFile(GetConcatManifestPath(session.RecordingId));

            // Coordinate manifest cleanup with writes, including writes made through a
            // second recovered RecordSession instance.
            var manifestPath = GetManifestPath(session.RecordingId);
            var gateKey = Path.GetFullPath(manifestPath);
            var manifestGate = ManifestWriteGates.GetOrAdd(gateKey, _ => new SemaphoreSlim(1, 1));
            await manifestGate.WaitAsync(cancellationToken);
            try
            {
                TryDeleteSpoolFile(manifestPath);
                foreach (var snapshot in Directory.EnumerateFiles(_spoolRoot, GetManifestSnapshotPattern(session.RecordingId), SearchOption.TopDirectoryOnly))
                    TryDeleteSpoolFile(snapshot);
                foreach (var temporaryManifest in Directory.EnumerateFiles(_spoolRoot, $"{session.RecordingId}.manifest.json.*.tmp", SearchOption.TopDirectoryOnly))
                    TryDeleteSpoolFile(temporaryManifest);
            }
            finally
            {
                manifestGate.Release();
            }
        }
        finally { session.StorageGate.Release(); }
    }

    public async Task<IReadOnlyList<RecordSession>> RecoverPendingSessionsAsync(CancellationToken cancellationToken = default)
    {
        var recovered = new List<RecordSession>();
        if (!Directory.Exists(_spoolRoot)) return recovered;

        // New saves are immutable, uniquely named snapshots. This avoids replacing an
        // existing manifest file (which can fail on Windows when the destination is
        // read-only, held by a scanner, or lacks DELETE permission). Keep the legacy
        // *.manifest.json format readable for recordings created by earlier builds.
        var manifestPaths = Directory.EnumerateFiles(_spoolRoot, "*.manifest.json", SearchOption.TopDirectoryOnly)
            .Concat(Directory.EnumerateFiles(_spoolRoot, "*.manifest.json.snapshot.*.json", SearchOption.TopDirectoryOnly))
            .Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToArray();

        var latestManifests = new Dictionary<string, (BunnyRecordingManifest Manifest, string Path, DateTime LastWriteUtc)>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        // Read every candidate with delete-sharing and select the newest valid state per
        // recording. A crash during creation can leave a partial snapshot; it is ignored
        // and the previous complete snapshot (or legacy manifest) remains recoverable.
        foreach (var candidatePath in manifestPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                BunnyRecordingManifest? candidate;
                await using (var stream = new FileStream(candidatePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true))
                {
                    candidate = await JsonSerializer.DeserializeAsync<BunnyRecordingManifest>(stream, _jsonOptions, cancellationToken);
                }

                if (candidate is null || string.IsNullOrWhiteSpace(candidate.RecordingId) || string.IsNullOrWhiteSpace(candidate.BunnyVideoId))
                    continue;

                var lastWriteUtc = File.GetLastWriteTimeUtc(candidatePath);
                if (!latestManifests.TryGetValue(candidate.RecordingId, out var existing) ||
                    candidate.UpdatedAtUtc > existing.Manifest.UpdatedAtUtc ||
                    (candidate.UpdatedAtUtc == existing.Manifest.UpdatedAtUtc && lastWriteUtc > existing.LastWriteUtc))
                {
                    latestManifests[candidate.RecordingId] = (candidate, candidatePath, lastWriteUtc);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Skipping unreadable Bunny recording manifest snapshot {Manifest}.", candidatePath);
            }
        }

        foreach (var latest in latestManifests.Values.OrderBy(x => x.Manifest.UpdatedAtUtc))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var manifest = latest.Manifest;
            var manifestPath = latest.Path;
            try
            {
                var spoolPath = GetSpoolPath(manifest.RecordingId);
                var segmentIndex = Math.Max(0, manifest.BunnySegmentIndex);
                if (segmentIndex > 10000)
                    throw new InvalidDataException($"Bunny recording {manifest.RecordingId} has an invalid segment index ({segmentIndex}).");

                var segmentPaths = Enumerable.Range(0, segmentIndex + 1)
                    .Select(index => GetSegmentPath(manifest.RecordingId, index, spoolPath))
                    .ToArray();
                var missingSegment = segmentPaths.FirstOrDefault(path => !File.Exists(path));
                if (missingSegment is not null)
                {
                    _logger.LogWarning("Bunny recording manifest {Manifest} references a missing media segment {Segment}; skipping recovery.", manifestPath, missingSegment);
                    continue;
                }

                var physicalLengths = segmentPaths.Select(path => new FileInfo(path).Length).ToArray();
                var physicalTotalLength = physicalLengths.Sum();
                var committedTotalLength = Math.Max(0, manifest.SpoolLength);
                var committedCurrentSegmentLength = manifest.BunnyCurrentSegmentLength;

                // Old manifests predate segment metadata; their entire spool is the first segment.
                if (segmentIndex == 0 && committedCurrentSegmentLength <= 0 && committedTotalLength > 0)
                    committedCurrentSegmentLength = committedTotalLength;

                if (physicalTotalLength > committedTotalLength)
                {
                    // Appends only ever write to the last segment, so any extra physical bytes
                    // belong to an uncommitted tail in that segment.
                    var excess = physicalTotalLength - committedTotalLength;
                    var currentLength = physicalLengths[^1];
                    if (excess > currentLength)
                        throw new InvalidDataException($"Bunny recording {manifest.RecordingId} has an invalid uncommitted tail.");
                    await using var recoveryFile = new FileStream(segmentPaths[^1], FileMode.Open, FileAccess.Write,
                        FileShare.Read | FileShare.Delete, 4096, useAsync: true);
                    recoveryFile.SetLength(currentLength - excess);
                    recoveryFile.Flush(flushToDisk: true);
                    physicalTotalLength = committedTotalLength;
                    committedCurrentSegmentLength = currentLength - excess;
                    physicalLengths[^1] = committedCurrentSegmentLength;
                }

                if (physicalTotalLength < committedTotalLength)
                    throw new InvalidDataException($"Bunny recording {manifest.RecordingId} is shorter than its committed manifest length ({physicalTotalLength} < {committedTotalLength}).");

                if (committedCurrentSegmentLength != physicalLengths[^1] && physicalTotalLength == committedTotalLength)
                    throw new InvalidDataException($"Bunny recording {manifest.RecordingId} has a current-segment length that does not match its manifest.");

                if (committedTotalLength <= 0)
                {
                    _logger.LogWarning("Bunny recording {RecordingId} has an empty spool; skipping recovery.", manifest.RecordingId);
                    continue;
                }

                var session = new RecordSession
                {
                    RecordingId = manifest.RecordingId,
                    MeetingId = manifest.MeetingId,
                    UserId = manifest.UserId,
                    UserConnectionId = string.Empty,
                    StorageProviderName = Name,
                    BunnyVideoId = manifest.BunnyVideoId,
                    BunnyLibraryId = manifest.BunnyLibraryId,
                    SpoolFilePath = spoolPath,
                    BunnyRecorderEpochId = string.IsNullOrWhiteSpace(manifest.BunnyRecorderEpochId)
                        ? Guid.NewGuid().ToString("N")
                        : manifest.BunnyRecorderEpochId,
                    BunnySegmentIndex = segmentIndex,
                    BunnyCurrentSegmentLength = committedCurrentSegmentLength,
                    TusUploadUrl = manifest.TusUploadUrl ?? string.Empty,
                    TusAuthorizationExpire = manifest.TusAuthorizationExpire,
                    TusUploadOffset = manifest.TusUploadOffset,
                    TusUploadComplete = manifest.TusUploadComplete,
                    SpoolLength = committedTotalLength,
                    PreparedUploadLength = manifest.PreparedUploadLength,
                    PreparedUploadContentType = manifest.PreparedUploadContentType ?? string.Empty,
                    RecordingTitle = manifest.RecordingTitle ?? string.Empty,
                    SessionReceivedSize = committedTotalLength,
                    SessionDataSize = committedTotalLength,
                    LastChunkId = manifest.LastChunkId ?? string.Empty,
                    IsOnComplete = true,
                    HasReceivedComplete = true,
                    IsDisconnectFinalized = !manifest.ExplicitlyCompleted,
                    DisconnectFinalizedAtUtc = manifest.ExplicitlyCompleted ? null : DateTime.UtcNow,
                    ExplicitlyCompleted = manifest.ExplicitlyCompleted,
                    FinalizationUploadStarted = manifest.FinalizationUploadStarted || manifest.TusUploadComplete || !string.IsNullOrWhiteSpace(manifest.TusUploadUrl),
                    NextProviderRetryAtUtc = manifest.NextProviderRetryAtUtc,
                    ProviderFinalizationBlocked = manifest.ProviderFinalizationBlocked,
                    ProviderFinalizationError = manifest.ProviderFinalizationError ?? string.Empty,
                    ProviderFinalizationBlockedAtUtc = manifest.ProviderFinalizationBlockedAtUtc,
                    RecorderActive = false
                };
                recovered.Add(session);
                await SaveSessionStateAsync(session, cancellationToken);
                _logger.LogWarning("Recovered incomplete Bunny recording {RecordingId}; finalizing its durable server-side media.", session.RecordingId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not recover Bunny recording manifest {Manifest}.", manifestPath);
            }
        }
        return recovered;
    }

    private async Task<bool> CreateTusUploadAsync(RecordSession session, long fileLength, string contentType, CancellationToken cancellationToken)
    {
        var (libraryId, apiKey) = GetCredentials();
        var expiration = DateTimeOffset.UtcNow.AddHours(GetUploadExpirationHours()).ToUnixTimeSeconds();
        var signature = CreateTusSignature(libraryId, apiKey, expiration, session.BunnyVideoId);
        var title = string.IsNullOrWhiteSpace(session.RecordingTitle) ? $"Meeting recording {session.RecordingId}" : session.RecordingTitle;
        var metadata = $"filetype {Convert.ToBase64String(Encoding.UTF8.GetBytes(contentType))},title {Convert.ToBase64String(Encoding.UTF8.GetBytes(title))}";

        var client = _httpClientFactory.CreateClient("BunnyStream");
        using var request = new HttpRequestMessage(HttpMethod.Post, TusEndpoint);
        AddTusAuthorizationHeaders(request, libraryId, session.BunnyVideoId, expiration, signature);
        request.Headers.TryAddWithoutValidation("Upload-Length", fileLength.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("Upload-Metadata", metadata);
        request.Content = new ByteArrayContent(Array.Empty<byte>());

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Created && !response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning("Bunny TUS resource creation failed for video {VideoId}: {Status} {Body}", session.BunnyVideoId, (int)response.StatusCode, body);
            return false;
        }

        var location = response.Headers.Location?.ToString();
        if (string.IsNullOrWhiteSpace(location) && response.Headers.TryGetValues("Location", out var locations))
            location = locations.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(location))
        {
            _logger.LogWarning("Bunny did not return a TUS Location header for video {VideoId}.", session.BunnyVideoId);
            return false;
        }

        // Do not use UriKind.Absolute as a generic first test here. A Bunny Location
        // header such as /tusupload/{id} is a relative HTTP path, but .NET can interpret
        // it as an absolute file:// URI. Always resolve scheme-less locations against
        // Bunny's HTTPS TUS endpoint and validate the resulting authority/path.
        session.TusUploadUrl = NormalizeTusUploadUrl(location);
        session.TusAuthorizationExpire = expiration;
        session.TusUploadOffset = 0;
        session.TusUploadComplete = false;
        session.NextProviderRetryAtUtc = null;
        await SaveManifestUnsafeAsync(session, cancellationToken);
        return true;
    }


    private static string NormalizeTusUploadUrl(string location)
    {
        if (string.IsNullOrWhiteSpace(location))
            throw new InvalidDataException("Bunny did not provide a valid TUS upload URL.");

        var value = location.Trim();
        Uri resolved;
        if (HasUriScheme(value))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var absolute))
                throw new InvalidDataException("Bunny returned an invalid absolute TUS upload URL.");
            resolved = absolute;

            // Repair manifests written by the old UriKind.Absolute handling when the
            // root-relative /tusupload/{id} path was persisted as file:///tusupload/{id}.
            var legacyFilePath = resolved.IsFile ? Uri.UnescapeDataString(resolved.AbsolutePath) : string.Empty;
            if (resolved.IsFile && legacyFilePath.StartsWith("/tusupload/", StringComparison.OrdinalIgnoreCase))
                resolved = new Uri(new Uri(TusEndpoint), legacyFilePath);
        }
        else
        {
            if (!Uri.TryCreate(value, UriKind.Relative, out var relative))
                throw new InvalidDataException("Bunny returned an invalid relative TUS upload URL.");
            resolved = new Uri(new Uri(TusEndpoint), relative);
        }

        if (!string.Equals(resolved.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolved.Host, "video.bunnycdn.com", StringComparison.OrdinalIgnoreCase) ||
            resolved.Port != 443 ||
            !resolved.AbsolutePath.StartsWith("/tusupload/", StringComparison.OrdinalIgnoreCase))
        {
            var scheme = resolved.IsAbsoluteUri ? resolved.Scheme : "relative";
            throw new InvalidDataException(
                $"Bunny returned an unsupported TUS upload URL (scheme '{scheme}'). Expected an HTTPS video.bunnycdn.com/tusupload resource.");
        }

        return resolved.AbsoluteUri;
    }

    private static bool HasUriScheme(string value)
    {
        var colon = value.IndexOf(':');
        if (colon <= 0 || !char.IsAsciiLetter(value[0])) return false;
        for (var i = 1; i < colon; i++)
        {
            var character = value[i];
            if (!char.IsAsciiLetterOrDigit(character) && character is not '+' and not '.' and not '-')
                return false;
        }
        return true;
    }

    private async Task SaveManifestUnsafeAsync(RecordSession session, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(session.RecordingId)) return;
        Directory.CreateDirectory(_spoolRoot);

        var path = GetManifestPath(session.RecordingId);
        var gateKey = Path.GetFullPath(path);
        var manifestGate = ManifestWriteGates.GetOrAdd(gateKey, _ => new SemaphoreSlim(1, 1));
        await manifestGate.WaitAsync(cancellationToken);

        string? snapshotPath = null;
        try
        {
            var manifest = new BunnyRecordingManifest
            {
                RecordingId = session.RecordingId,
                MeetingId = session.MeetingId,
                UserId = session.UserId,
                BunnyVideoId = session.BunnyVideoId,
                BunnyLibraryId = session.BunnyLibraryId,
                LastChunkId = session.LastChunkId,
                TusUploadUrl = session.TusUploadUrl,
                TusAuthorizationExpire = session.TusAuthorizationExpire,
                TusUploadOffset = session.TusUploadOffset,
                TusUploadComplete = session.TusUploadComplete,
                ExplicitlyCompleted = session.ExplicitlyCompleted,
                FinalizationUploadStarted = session.FinalizationUploadStarted,
                NextProviderRetryAtUtc = session.NextProviderRetryAtUtc,
                ProviderFinalizationBlocked = session.ProviderFinalizationBlocked,
                ProviderFinalizationError = session.ProviderFinalizationError,
                ProviderFinalizationBlockedAtUtc = session.ProviderFinalizationBlockedAtUtc,
                SpoolLength = session.SpoolLength,
                BunnyRecorderEpochId = session.BunnyRecorderEpochId,
                BunnySegmentIndex = session.BunnySegmentIndex,
                BunnyCurrentSegmentLength = session.BunnyCurrentSegmentLength,
                PreparedUploadLength = session.PreparedUploadLength,
                PreparedUploadContentType = session.PreparedUploadContentType,
                RecordingTitle = session.RecordingTitle,
                UpdatedAtUtc = DateTime.UtcNow
            };

            // Never overwrite an existing manifest on Windows. A destination can deny
            // DELETE/rename access even though the process can create files in this folder.
            // Each snapshot is a new file; recovery picks the newest complete valid one.
            var snapshotName = $"{Path.GetFileName(path)}.snapshot.{manifest.UpdatedAtUtc.Ticks:D19}.{Guid.NewGuid():N}.json";
            snapshotPath = Path.Combine(_spoolRoot, snapshotName);

            // Write directly to a unique CreateNew path. If the process crashes mid-write,
            // recovery rejects the incomplete JSON and falls back to the previous snapshot.
            await using (var stream = new FileStream(snapshotPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, manifest, _jsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            PruneOldManifestSnapshots(path);
        }
        catch
        {
            if (snapshotPath is not null)
                TryDeleteSpoolFile(snapshotPath);
            throw;
        }
        finally
        {
            manifestGate.Release();
        }
    }

    private string GetManifestSnapshotPattern(string recordingId) =>
        $"{recordingId}.manifest.json.snapshot.*.json";

    private void PruneOldManifestSnapshots(string manifestPath)
    {
        try
        {
            var directory = Path.GetDirectoryName(manifestPath)!;
            var pattern = $"{Path.GetFileName(manifestPath)}.snapshot.*.json";
            var snapshots = Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToArray();

            // Retain several known-good generations so recovery survives a torn newest file.
            foreach (var oldSnapshot in snapshots.Skip(3))
                TryDeleteSpoolFile(oldSnapshot);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not prune old Bunny manifest snapshots for {Manifest}.", manifestPath);
        }
    }

    private void TryDeleteSpoolFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not delete Bunny spool file {SpoolFile}; it will be cleaned up on a later pass.", path);
        }
    }

    private string ResolveFfmpegExecutable()
    {
        var configuredPath = _configuration["BunnyStream:FFmpegPath"]?.Trim();
        var executable = string.IsNullOrWhiteSpace(configuredPath) ? "ffmpeg" : configuredPath;

        // An explicitly configured path is resolved relative to the application directory,
        // not to the shell/systemd working directory.
        if (Path.IsPathRooted(executable) || executable.Contains(Path.DirectorySeparatorChar) || executable.Contains(Path.AltDirectorySeparatorChar))
        {
            var explicitPath = Path.IsPathRooted(executable)
                ? executable
                : Path.GetFullPath(executable, AppContext.BaseDirectory);
            if (!File.Exists(explicitPath))
            {
                throw new FileNotFoundException(
                    $"FFmpeg was not found at '{explicitPath}'. Install FFmpeg or set BunnyStream:FFmpegPath to its absolute executable path.",
                    explicitPath);
            }
            return explicitPath;
        }

        var searchDirectories = (System.Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (!OperatingSystem.IsWindows())
        {
            // Include common Linux locations because systemd units sometimes provide a reduced PATH.
            searchDirectories.AddRange(new[] { "/usr/bin", "/usr/local/bin", "/bin" });
        }

        var extensions = OperatingSystem.IsWindows() && string.IsNullOrEmpty(Path.GetExtension(executable))
            ? new[] { ".exe", ".cmd", ".bat", string.Empty }
            : new[] { string.Empty };

        foreach (var directory in searchDirectories.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, executable + extension);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        }

        throw new FileNotFoundException(
            $"FFmpeg executable '{executable}' was not found on PATH. On Debian/Ubuntu install it with 'sudo apt-get update && sudo apt-get install -y ffmpeg', or set BunnyStream:FFmpegPath to the absolute executable path.",
            executable);
    }

    private static string EscapeFfconcatPath(string path)
    {
        // FFmpeg concat files use their own quoted-path syntax. Forward slashes are accepted
        // on Windows too and avoid treating the drive/path backslashes as escapes.
        var normalized = Path.GetFullPath(path).Replace('\\', '/');
        return normalized.Replace("'", "'\\''", StringComparison.Ordinal);
    }

    private string GetSpoolPath(string recordingId)
    {
        if (!Guid.TryParse(recordingId, out _))
            throw new ArgumentException("Recording IDs must be GUIDs before using them as spool file names.", nameof(recordingId));
        return Path.Combine(_spoolRoot, $"{recordingId}.webm");
    }

    private string GetSegmentPath(RecordSession session, int segmentIndex) =>
        GetSegmentPath(session.RecordingId, segmentIndex, session.SpoolFilePath);

    private string GetSegmentPath(string recordingId, int segmentIndex, string? primarySpoolPath = null)
    {
        if (!Guid.TryParse(recordingId, out _))
            throw new ArgumentException("Recording IDs must be GUIDs before using them as spool file names.", nameof(recordingId));
        return segmentIndex <= 0
            ? (string.IsNullOrWhiteSpace(primarySpoolPath) ? GetSpoolPath(recordingId) : primarySpoolPath)
            : Path.Combine(_spoolRoot, $"{recordingId}.segment-{segmentIndex + 1:D4}.webm");
    }

    private IReadOnlyList<string> GetRecordingSegmentPaths(RecordSession session)
    {
        if (session.BunnySegmentIndex < 0 || session.BunnySegmentIndex > 10000)
            throw new InvalidDataException($"Bunny recording {session.RecordingId} has an invalid segment index ({session.BunnySegmentIndex}).");
        return Enumerable.Range(0, session.BunnySegmentIndex + 1)
            .Select(index => GetSegmentPath(session, index))
            .ToArray();
    }

    private string GetConcatManifestPath(string recordingId)
    {
        if (!Guid.TryParse(recordingId, out _))
            throw new ArgumentException("Recording IDs must be GUIDs before using them as spool file names.", nameof(recordingId));
        return Path.Combine(_spoolRoot, $"{recordingId}.concat.ffconcat");
    }

    private string GetPreparedUploadPath(string recordingId)
    {
        if (!Guid.TryParse(recordingId, out _))
            throw new ArgumentException("Recording IDs must be GUIDs before using them as spool file names.", nameof(recordingId));
        return Path.Combine(_spoolRoot, $"{recordingId}.upload.mkv");
    }

    private string GetPreparedUploadTemporaryPath(string recordingId)
    {
        if (!Guid.TryParse(recordingId, out _))
            throw new ArgumentException("Recording IDs must be GUIDs before using them as spool file names.", nameof(recordingId));
        return Path.Combine(_spoolRoot, $"{recordingId}.uploading.mkv");
    }

    private string GetManifestPath(string recordingId) => Path.Combine(_spoolRoot, $"{recordingId}.manifest.json");

    private (string LibraryId, string ApiKey) GetCredentials()
    {
        var libraryId = _configuration["BunnyStream:LibraryId"];
        var apiKey = _configuration["BunnyStream:ApiKey"];
        if (string.IsNullOrWhiteSpace(libraryId) || string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Bunny Stream is selected but BunnyStream:LibraryId or BunnyStream:ApiKey is missing from configuration.");
        return (libraryId.Trim(), apiKey.Trim());
    }

    private int GetUploadExpirationHours()
    {
        var configured = _configuration.GetValue<int?>("BunnyStream:UploadExpirationHours");
        return Math.Clamp(configured ?? 168, 1, 720);
    }

    public static string BuildEmbedUrl(string libraryId, string videoId) =>
        $"https://player.mediadelivery.net/embed/{Uri.EscapeDataString(libraryId)}/{Uri.EscapeDataString(videoId)}";

    private static string CreateTusSignature(string libraryId, string apiKey, long expiration, string videoId)
    {
        var input = Encoding.UTF8.GetBytes($"{libraryId}{apiKey}{expiration}{videoId}");
        return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
    }

    private static void AddTusAuthorizationHeaders(HttpRequestMessage request, string libraryId, string videoId, long expiration, string signature)
    {
        request.Headers.TryAddWithoutValidation("Tus-Resumable", TusVersion);
        request.Headers.TryAddWithoutValidation("AuthorizationSignature", signature);
        request.Headers.TryAddWithoutValidation("AuthorizationExpire", expiration.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("LibraryId", libraryId);
        request.Headers.TryAddWithoutValidation("VideoId", videoId);
    }

    private sealed class BunnyCreateVideoResponse
    {
        public string Guid { get; set; } = string.Empty;
    }

    private sealed class BunnyVideoDetails
    {
        public string Guid { get; set; } = string.Empty;
        public int Status { get; set; }
        public double Length { get; set; }
        public string? ThumbnailUrl { get; set; }
    }

    private static bool LooksLikeInvalidWebMedia(string? diagnostic)
    {
        if (string.IsNullOrWhiteSpace(diagnostic)) return false;
        string[] damageIndicators =
        [
            "EBML header parsing failed",
            "Invalid data found when processing input",
            "End of file",
            "File ended prematurely",
            "Error parsing the packet header",
            "Too many invisible frames",
            "Error submitting packet to decoder",
            "Error submitting a packet to the muxer",
            "Error applying bitstream filters",
            "Error muxing a packet",
            "Error decoding packet",
            "Error parsing Opus packet",
            "corrupt decoded frame",
            "corrupt input packet",
            "damaged",
            "truncated"
        ];
        return damageIndicators.Any(indicator => diagnostic.Contains(indicator, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class BunnyPermanentMediaException : Exception
    {
        public BunnyPermanentMediaException(string message) : base(message) { }
        public BunnyPermanentMediaException(string message, Exception innerException) : base(message, innerException) { }
    }

    private sealed class BunnyRecordingManifest
    {
        public string RecordingId { get; set; } = string.Empty;
        public string MeetingId { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public string BunnyVideoId { get; set; } = string.Empty;
        public string BunnyLibraryId { get; set; } = string.Empty;
        public string LastChunkId { get; set; } = string.Empty;
        public string TusUploadUrl { get; set; } = string.Empty;
        public long TusAuthorizationExpire { get; set; }
        public long TusUploadOffset { get; set; }
        public long SpoolLength { get; set; }
        public string BunnyRecorderEpochId { get; set; } = string.Empty;
        public int BunnySegmentIndex { get; set; }
        public long BunnyCurrentSegmentLength { get; set; }
        public long PreparedUploadLength { get; set; }
        public string? PreparedUploadContentType { get; set; }
        public bool TusUploadComplete { get; set; }
        public bool ExplicitlyCompleted { get; set; }
        public bool FinalizationUploadStarted { get; set; }
        public DateTime? NextProviderRetryAtUtc { get; set; }
        public bool ProviderFinalizationBlocked { get; set; }
        public string ProviderFinalizationError { get; set; } = string.Empty;
        public DateTime? ProviderFinalizationBlockedAtUtc { get; set; }
        public string RecordingTitle { get; set; } = string.Empty;
        public DateTime UpdatedAtUtc { get; set; }
    }
}
