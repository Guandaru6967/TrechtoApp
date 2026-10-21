using Microsoft.JSInterop;
using TrechtoStreamSDK.Client.Services.EventArguments;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class RecordingService
          {
                    [JSInvokable]
                    public async Task OnDataAvailable(byte[] data)
                    {
                              await  PushChunk(data);
                    }

                    [JSInvokable]
                    public void OnRecordingErrorJS(string error)
                    {
                              OnRecordingError?.Invoke(this, new RecordingErrorEventArgs { ErrorMessage = error });
                    }

                    [JSInvokable]
                    public void OnRecordingStopped()
                    {
                              OnMediaRecordingStop?.Invoke(this, EventArgs.Empty);
                    }
          }
}
