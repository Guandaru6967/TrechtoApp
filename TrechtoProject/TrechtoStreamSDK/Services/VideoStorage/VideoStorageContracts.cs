using TrechtoStreamingSDK.Services;

namespace TrechtoStreamingSDK.Services.VideoStorage;

public sealed class VideoUploadTarget
{
    public string Provider { get; init; } = string.Empty;
    public string UploadUrl { get; init; } = string.Empty;
    public string VideoId { get; init; } = string.Empty;
    public string LibraryId { get; init; } = string.Empty;
    public string UploadId { get; init; } = string.Empty;
    public string AssetId { get; init; } = string.Empty;
    public string PlaybackId { get; init; } = string.Empty;
    public string PlaybackUrl { get; init; } = string.Empty;
    public string SpoolFilePath { get; init; } = string.Empty;
}

public sealed class VideoAssetStatus
{
    public int StatusCode { get; init; }
    public bool IsReady { get; init; }
    public bool IsFailed { get; init; }
    public double DurationSeconds { get; init; }
    public string ThumbnailUrl { get; init; } = string.Empty;
}

public interface IVideoStorageProvider
{
    string Name { get; }
    Task<VideoUploadTarget> CreateRecordingAsync(string recordingId, string title, CancellationToken cancellationToken = default);
    Task InitializeSessionAsync(RecordSession session, CancellationToken cancellationToken = default);
    Task<bool> AppendChunkAsync(RecordSession session, byte[] data, bool isFinalChunk, CancellationToken cancellationToken = default);
    Task<bool> CompleteAsync(RecordSession session, CancellationToken cancellationToken = default);
    Task SaveSessionStateAsync(RecordSession session, CancellationToken cancellationToken = default);
    Task<VideoAssetStatus?> GetAssetStatusAsync(string videoId, CancellationToken cancellationToken = default);
    Task DeleteAsync(string videoId, CancellationToken cancellationToken = default);
    Task CleanupSessionAsync(RecordSession session, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RecordSession>> RecoverPendingSessionsAsync(CancellationToken cancellationToken = default);
}


/// <summary>Optional capability for providers that must separate media emitted by new browser MediaRecorder instances.</summary>
public interface IRecorderEpochAwareVideoStorageProvider
{
    Task BeginRecorderEpochAsync(RecordSession session, string recorderEpochId, CancellationToken cancellationToken = default);
}

public interface IVideoStorageProviderFactory
{
    IVideoStorageProvider Current { get; }
    IVideoStorageProvider Get(string providerName);
    IVideoStorageProvider GetForRecording(string? videoUrl, string? providerName = null);
}
