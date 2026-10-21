namespace TrechtoStreamSDK.Client.Services.Models
{
          public class RecordingSession
          {
                    public bool IsOnComplete { get; set; } = false;
                    public bool IsLoaded { get; set; } = false;
                    public bool IsOnUpload { get; set; } = false;
                    public bool IsComplete { get; set; } = false;
                    public bool IsStarted { get; set; } = false;
                    public long LastUploadLength { get; set; } = 0;
                    public string UploadUrl { get; set; } = string.Empty;
                    public string MeetingId { get; set; } = string.Empty;
                    public string RecordingId { get; set; } = string.Empty;
          }
}
