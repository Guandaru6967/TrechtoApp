using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Client.Services.Models
{
          public class RecordingEventError 
          {
                    public string Message { get; set; } = string.Empty;
          }
          public enum RecorderState 
          {
                    Recording,
                    Paused,
                    Inactive

          }
          public class MediaRecorder : IAsyncDisposable
          {
                    private readonly IJSRuntime JS;
                    private IJSObjectReference? JSModule;
                    private readonly string id = Guid.NewGuid().ToString();
                    public RecorderState State { get; set; } = RecorderState.Inactive;
                    private DotNetObjectReference<MediaRecorder>? MediaRecorderDotNetRef;

                    public event Func<byte[], Task>? OnDataAvailable;
                    public event EventHandler OnStop;
                    public event EventHandler OnStart;
                    public event EventHandler OnError;
                    public event EventHandler OnPause;
                    public event EventHandler OnResume;
                    public bool IsRecording { get; set; } = false;
                    public MediaRecorder(IJSRuntime js)
                    {
                              JS = js;
                    }

                

                    private async Task EnsureModule()
                    {
                              if (JSModule == null)
                              {
                                        JSModule = await JS.InvokeAsync<IJSObjectReference>(
                                            "import", "./js/MediaRecorderJS.js");
                              }
                    }

                    public async Task CreateAsync(IJSObjectReference mediaStream, object? options = null)
                    {
                              await EnsureModule();

                              MediaRecorderDotNetRef = DotNetObjectReference.Create(this);

                              await JSModule!.InvokeVoidAsync(
                                  "createRecorder",
                                  id,
                                  mediaStream,
                                  options,
                                  MediaRecorderDotNetRef
                              );
                    }

                    public async Task StartAsync(int? timeSlice = null)
                    {
                              await EnsureModule();
                              Console.WriteLine("MediaRecorder started...");
                              await JSModule!.InvokeVoidAsync("start", id, timeSlice);
                    }

                    public async Task DownloadWebm(string filename, byte[] data) 
                    {
                              await JSModule!.InvokeVoidAsync("download",filename,data);
                    }

                    public async Task  StopAsync()
                    {
                              await EnsureModule();

                              var blob = await JSModule!.InvokeAsync<IJSObjectReference>("stop", id);
                              //return await blob.InvokeAsync<byte[]>("arrayBuffer");
                    }

                    public async Task PauseAsync()
                    {
                              await EnsureModule();
                              await JSModule!.InvokeVoidAsync("pause", id);
                    }

                    public async Task ResumeAsync()
                    {
                              await EnsureModule();
                              await JSModule!.InvokeVoidAsync("resume", id);
                    }

                    public async Task<string?> GetStateAsync()
                    {
                              await EnsureModule();
                              return await JSModule!.InvokeAsync<string?>("getState", id);
                    }
                    
                    [JSInvokable]
                    public async Task OnStartJS()
                    {
                              OnStart?.Invoke(this, EventArgs.Empty);
                              State = RecorderState.Recording;
                              IsRecording = true;
                    }
                    
                    [JSInvokable]
                    public async Task OnStopJS()
                    { 
                              OnStop?.Invoke(this, EventArgs.Empty);
                              IsRecording = false;
                              State = RecorderState.Inactive;
                    }
                    
                    [JSInvokable]
                    public async Task OnResumeJS()
                    {
                              OnResume?.Invoke(this, EventArgs.Empty);
                              IsRecording = true;
                              State = RecorderState.Recording;
                    }
                    
                    [JSInvokable]
                    public async Task OnPauseJS()
                    {
                              OnPause?.Invoke(this, EventArgs.Empty);
                              IsRecording = false;
                              State = RecorderState.Paused;
                    }
                    
                    [JSInvokable]
                    public async Task OnErrorJS(string error)
                    {
                              OnError?.Invoke(this, new ErrorEventArgs(new Exception(error)));
                    }
                    // 🔥 Called from JS
                    [JSInvokable]
                    public async Task OnDataAvailableJS(byte[] data)
                    {
                              if (OnDataAvailable != null)
                              {
                                        await OnDataAvailable.Invoke(data);
                              }
                    }

                    public async ValueTask DisposeAsync()
                    {
                              if (JSModule != null)
                              {
                                        await JSModule.InvokeVoidAsync("dispose", id);
                                        await JSModule.DisposeAsync();
                              }

                              MediaRecorderDotNetRef?.Dispose();
                    }

          }
}
