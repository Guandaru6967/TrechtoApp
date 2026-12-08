using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TrechtoStreamingSDK.Services;
using TrechtoStreamingSDK.Services.VideoStorage;
using TrechtoStreamSDK.Client.Services;

namespace TrechtoStreamingSDK.Services.VideoStorage.Providers;

// Keeps the existing Mux direct-upload behavior behind the same provider contract
// used by Bunny Stream. Existing Mux recordings remain playable and manageable.
public sealed class MuxVideoStorageProvider : IVideoStorageProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public MuxVideoStorageProvider(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public string Name => "Mux";

    public async Task<VideoUploadTarget> CreateRecordingAsync(string recordingId, string title, CancellationToken cancellationToken = default)
    {
        var tokenId = _configuration["MUX:MUX_TOKEN_ID"];
        var tokenSecret = _configuration["MUX:MUX_TOKEN_SECRET"];
        if (string.IsNullOrWhiteSpace(tokenId) || string.IsNullOrWhiteSpace(tokenSecret))
            throw new InvalidOperationException("Mux is selected as the video provider, but MUX:MUX_TOKEN_ID or MUX:MUX_TOKEN_SECRET is missing.");

        var client = _httpClientFactory.CreateClient("MuxVideoStorage");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.mux.com/video/v1/uploads");
        var payload = new
        {
            new_asset_settings = new
            {
                id = recordingId,
                playback_policy = new[] { "public" },
                video_quality = "plus",
                max_resolution_tier = "1080p",
                meta = new { external_id = recordingId, title }
            },
            cors_origin = _configuration["MUX:CorsOrigin"] ?? "https://meet.trecho.in"
        };
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{tokenId}:{tokenSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Mux upload creation failed ({(int)response.StatusCode}): {body}");

        var upload = JsonSerializer.Deserialize<MuxUploadResponse>(body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (upload?.Data is null || string.IsNullOrWhiteSpace(upload.Data.Url) || string.IsNullOrWhiteSpace(upload.Data.Id))
            throw new InvalidOperationException("Mux returned an incomplete direct-upload response.");

        return new VideoUploadTarget
        {
            Provider = Name,
            UploadUrl = upload.Data.Url,
            UploadId = upload.Data.Id,
            AssetId = upload.Data.AssetId ?? string.Empty,
            PlaybackId = string.Empty,
            PlaybackUrl = upload.Data.Url
        };
    }

    public Task InitializeSessionAsync(RecordSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public async Task<bool> AppendChunkAsync(RecordSession session, byte[] data, bool isFinalChunk, CancellationToken cancellationToken = default)
    {
        if (data.Length == 0) return true;
        var offset = session.LastUploadLength;
        var range = isFinalChunk
            ? $"bytes {offset}-{offset + data.LongLength - 1}/{offset + data.LongLength}"
            : $"bytes {offset}-{offset + data.LongLength - 1}/*";

        using var content = new ByteArrayContent(data);
        content.Headers.ContentLength = data.LongLength;
        content.Headers.TryAddWithoutValidation("Content-Range", range);
        try
        {
            var client = _httpClientFactory.CreateClient("MuxVideoStorage");
            using var response = await client.PutAsync(session.UploadPath, content, cancellationToken);
            if (response.IsSuccessStatusCode || (int)response.StatusCode == 308)
            {
                session.LastUploadLength += data.LongLength;
                return true;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            AppLog.Log($"Mux chunk upload failed ({(int)response.StatusCode} {response.StatusCode}); range {range}; response: {body}");
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLog.Log($"Mux chunk upload failed for recording {session.RecordingId}: {ex.Message}");
            return false;
        }
    }

    public Task<bool> CompleteAsync(RecordSession session, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task SaveSessionStateAsync(RecordSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<VideoAssetStatus?> GetAssetStatusAsync(string videoId, CancellationToken cancellationToken = default) => Task.FromResult<VideoAssetStatus?>(null);
    public async Task DeleteAsync(string videoId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(videoId)) return;
        var tokenId = _configuration["MUX:MUX_TOKEN_ID"];
        var tokenSecret = _configuration["MUX:MUX_TOKEN_SECRET"];
        if (string.IsNullOrWhiteSpace(tokenId) || string.IsNullOrWhiteSpace(tokenSecret)) return;
        var client = _httpClientFactory.CreateClient("MuxVideoStorage");
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"https://api.mux.com/video/v1/assets/{Uri.EscapeDataString(videoId)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{tokenId}:{tokenSecret}")));
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
    public Task CleanupSessionAsync(RecordSession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<RecordSession>> RecoverPendingSessionsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RecordSession>>(Array.Empty<RecordSession>());
}
