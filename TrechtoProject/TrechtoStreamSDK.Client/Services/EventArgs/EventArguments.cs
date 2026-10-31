namespace TrechtoStreamSDK.Client.Services.EventArguments
{
          public enum RecordErrorSeverity
          {
                    None = -0x02,
                    Temporary = 0x00,
                    Permanent = 0x01,
          }
          public class RecordingInfoEventArgs : EventArgs
          {
                    public string Message { get; set; } = string.Empty;
          }
          public class RecordingErrorEventArgs : EventArgs
          {
                    public string ErrorMessage { get; set; } = string.Empty;
                    public RecordErrorSeverity Severity { get; set; } = RecordErrorSeverity.None;
          }
}

