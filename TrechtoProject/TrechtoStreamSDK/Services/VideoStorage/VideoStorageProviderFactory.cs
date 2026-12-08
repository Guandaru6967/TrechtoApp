using TrechtoStreamingSDK.Services.VideoStorage.Providers;

namespace TrechtoStreamingSDK.Services.VideoStorage;

public sealed class VideoStorageProviderFactory : IVideoStorageProviderFactory
{
    private readonly IConfiguration _configuration;
    private readonly IReadOnlyDictionary<string, IVideoStorageProvider> _providers;

    public VideoStorageProviderFactory(
        IConfiguration configuration,
        MuxVideoStorageProvider mux,
        BunnyStreamVideoStorageProvider bunny)
    {
        _configuration = configuration;
        _providers = new Dictionary<string, IVideoStorageProvider>(StringComparer.OrdinalIgnoreCase)
        {
            [mux.Name] = mux,
            [bunny.Name] = bunny
        };
    }

    public IVideoStorageProvider Current
    {
        get
        {
            var configured = _configuration["VideoStorage:Provider"];
            return Get(string.IsNullOrWhiteSpace(configured) ? "BunnyStream" : configured);
        }
    }

    public IVideoStorageProvider Get(string providerName)
    {
        if (string.IsNullOrWhiteSpace(providerName))
            return Current;

        if (_providers.TryGetValue(providerName.Trim(), out var provider))
            return provider;

        throw new InvalidOperationException($"Video storage provider '{providerName}' is not registered. Supported providers: {string.Join(", ", _providers.Keys)}.");
    }

    public IVideoStorageProvider GetForRecording(string? videoUrl, string? providerName = null)
    {
        if (!string.IsNullOrWhiteSpace(providerName))
            return Get(providerName);

        // Old database rows do not have a provider column. The Bunny embed URL is
        // therefore the backward-compatible provider marker for newly-created rows.
        if (!string.IsNullOrWhiteSpace(videoUrl) &&
            Uri.TryCreate(videoUrl, UriKind.Absolute, out var uri) &&
            uri.Host.Equals("player.mediadelivery.net", StringComparison.OrdinalIgnoreCase))
            return Get("BunnyStream");

        return Get("Mux");
    }
}
