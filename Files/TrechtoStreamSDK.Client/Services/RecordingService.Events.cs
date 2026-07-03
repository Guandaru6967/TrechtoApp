using TrechtoStreamSDK.Client.Services.EventArguments;

namespace TrechtoStreamSDK.Client.Services
{
          public partial  class RecordingService
          {
                    public event EventHandler? OnRecordUploadComplete;

                    public event EventHandler<RecordingInfoEventArgs>? OnRecordingInfo;

                    public event EventHandler<RecordingErrorEventArgs> OnRecordingError;

                    public event EventHandler OnRecordSessionDisConnected;

                    public event EventHandler OnRecordSessionConnected;

                    public event EventHandler? OnMediaRecordingStop;

                    public event EventHandler? OnDataUpload;
          }
}
