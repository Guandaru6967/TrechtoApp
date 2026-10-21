using System.Text.Json.Serialization;

namespace TrechtoStreamingSDK.Services.VideoStorage
{
          public class MuxAssetListResponse 
          {
                    [JsonPropertyName("data")]
                    public List<MuxAsset> Data { get; set; } = new List<MuxAsset> { };
          }
          public class MuxAssetResponse
          {
                    /* [JsonPropertyName("data")]
                     public MuxAsset Data { get; set; } = null;*/
                    [JsonPropertyName("data")]
                    public MuxAsset Data { get; set; } = new MuxAsset{ };
          }

          public class MuxAsset
          {
                    [JsonPropertyName("id")]
                    public string Id { get; set; } = string.Empty;

                    [JsonPropertyName("status")]
                    public string Status { get; set; } = string.Empty;

                    [JsonPropertyName("duration")]
                    public double Duration { get; set; }

                    [JsonPropertyName("created_at")]
                    public string CreatedAt { get; set; } // Unix timestamp

                    [JsonPropertyName("aspect_ratio")]
                    public string AspectRatio { get; set; } = string.Empty;

                    [JsonPropertyName("playback_ids")]
                    public List<MuxPlaybackId> PlaybackIds { get; set; } = new List<MuxPlaybackId>();

                    [JsonPropertyName("tracks")]
                    public List<MuxTrack> Tracks { get; set; } = new List<MuxTrack>();

                    [JsonPropertyName("max_stored_resolution")]
                    public string MaxStoredResolution { get; set; } = string.Empty;

                    [JsonPropertyName("resolution_tier")]
                    public string ResolutionTier { get; set; } = string.Empty;

                    [JsonPropertyName("max_stored_frame_rate")]
                    public double MaxStoredFrameRate { get; set; }

                    [JsonPropertyName("master_access")]
                    public string MasterAccess { get; set; } = string.Empty;

                    [JsonPropertyName("encoding_tier")]
                    public string EncodingTier { get; set; } = string.Empty;

                    [JsonPropertyName("video_quality")]
                    public string VideoQuality { get; set; } = string.Empty;
          }

          public class MuxPlaybackId
          {
                    [JsonPropertyName("id")]
                    public string Id { get; set; } = string.Empty;

                    [JsonPropertyName("policy")]
                    public string Policy { get; set; }=string.Empty;
          }

          public class MuxTrack
          {
                    [JsonPropertyName("id")]
                    public string Id { get; set; } = string.Empty;

                    [JsonPropertyName("type")]
                    public string Type { get; set; } = string.Empty; // "video" or "audio"

                    [JsonPropertyName("duration")]
                    public double Duration { get; set; } = 0;

                    // Video-specific fields
                    [JsonPropertyName("max_width")]
                    public int? MaxWidth { get; set; }

                    [JsonPropertyName("max_height")]
                    public int? MaxHeight { get; set; }

                    [JsonPropertyName("max_frame_rate")]
                    public double? MaxFrameRate { get; set; }

                    // Audio-specific fields
                    [JsonPropertyName("max_channels")]
                    public int? MaxChannels { get; set; }
          }
          public class MuxUploadResponse
          {
                    [JsonPropertyName("data")]
                    public MuxUploadData Data { get; set; }
          }

          public class MuxUploadData
          {


                    [JsonPropertyName("id")]
                    public string Id { get; set; }= string.Empty;
                    [JsonPropertyName("asset_id")]
                    public string AssetId { get; set; } = string.Empty;
                    [JsonPropertyName("url")]
                    public string Url { get; set; }=string.Empty;

                    [JsonPropertyName("timeout")]
                    public int Timeout { get; set; }

                    [JsonPropertyName("test")]
                    public bool Test { get; set; }

                    [JsonPropertyName("status")]
                    public string Status { get; set; } = string.Empty;

                    [JsonPropertyName("new_asset_settings")]
                    public NewAssetSettings NewAssetSettings { get; set; }
          }

          public class NewAssetSettings
          {
                    [JsonPropertyName("video_quality")]
                    public string VideoQuality { get; set; } = string.Empty;

                    [JsonPropertyName("playback_policies")]
                    public string[] PlaybackPolicies { get; set; }
          }
}
