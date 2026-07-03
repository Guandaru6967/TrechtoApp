using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Services
{         public partial class MediaSfuService 
          {

                    // Helper class for recording response
                    private class RecordingResponse
                    {
                              public bool success { get; set; } = false;
                              public string reason { get; set; } = string.Empty;
                              public object recordState { get; set; } = new object();
                    }
                    /// <summary>
                    /// Starts recording.
                    /// </summary>
                    public async Task<(bool Success, string Reason, object RecordState)> StartRecordingAsync(string roomName,
                        object userRecordingParams) // You can define a strongly-typed class for userRecordingParams
                    {
                              EnsureInitialized();
                              var response = await _jsRuntime.InvokeAsync<RecordingResponse>("MediaSfuMethods.startRecording", roomName, userRecordingParams);
                              return (response.success, response.reason, response.recordState);
                    }


          }
          public partial class MediaSfuService : IAsyncDisposable
          {
                    private readonly IJSRuntime _jsRuntime;
                    private DotNetObjectReference<MediaSfuService> _dotNetRef;
                    private bool _isInitialized = false;

                    // Events that correspond to JavaScript callbacks
                    public event EventHandler<string> Connected;
                    public event EventHandler StartBuffersReceived;

                    public MediaSfuService(IJSRuntime jsRuntime)
                    {
                              _jsRuntime = jsRuntime;
                              _dotNetRef = DotNetObjectReference.Create(this);
                    }

                    /// <summary>
                    /// Connects to the media socket and sets up event forwarding.
                    /// </summary>
                    public async Task<string> ConnectAsync(string apiUserName, string apiKey, string apiToken, string link)
                    {
                              if (_isInitialized)
                                        throw new InvalidOperationException("Already connected or connecting.");

                              // Register .NET callbacks for JavaScript events
                              await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.onConnected", _dotNetRef, nameof(OnConnected));
                              await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.onStartBuffers", _dotNetRef, nameof(OnStartBuffers));

                              var socketId = await _jsRuntime.InvokeAsync<string>("MediaSfuMethods.connect", apiUserName, apiKey, apiToken, link);
                              _isInitialized = true;
                              return socketId;
                    }

                    // These methods are called from JavaScript via DotNetObjectReference
                    [JSInvokable]
                    public void OnConnected(string socketId)
                    {
                              Connected?.Invoke(this, socketId);
                    }

                    [JSInvokable]
                    public void OnStartBuffers()
                    {
                              StartBuffersReceived?.Invoke(this, EventArgs.Empty);
                    }

                    /// <summary>
                    /// Emits startBuffer event.
                    /// </summary>
                    public async Task<bool> StartBufferAsync(string roomName, string member)
                    {
                              EnsureInitialized();
                              return await _jsRuntime.InvokeAsync<bool>("MediaSfuMethods.startBuffer", roomName, member);
                    }

                    /// <summary>
                    /// Emits consumer-resume event.
                    /// </summary>
                    public async Task<bool> ConsumerResumeAsync(string serverConsumerId)
                    {
                              EnsureInitialized();
                              return await _jsRuntime.InvokeAsync<bool>("MediaSfuMethods.consumerResume", serverConsumerId);
                    }
                    
                    /// <summary>
                    /// Updates screen layout.
                    /// </summary>
                    public async Task UpdateScreenClientAsync(string roomName, string[] names, int mainPercent, string mainScreenPerson, string viewType)
                    {
                              EnsureInitialized();
                              await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.updateScreenClient", roomName, names, mainPercent, mainScreenPerson, viewType);
                    }

                    /// <summary>
                    /// Disconnects the socket.
                    /// </summary>
                    public async Task DisconnectAsync()
                    {
                              if (_isInitialized)
                              {
                                        await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.disconnect");
                                        _isInitialized = false;
                              }
                    }

                    private void EnsureInitialized()
                    {
                              if (!_isInitialized)
                                        throw new InvalidOperationException("Service not connected. Call ConnectAsync first.");
                    }


                    public async ValueTask DisposeAsync()
                    {
                              if (_isInitialized)
                              {
                                        await DisconnectAsync();
                              }
                              _dotNetRef?.Dispose();
                    }
          }
          public partial class MediaSfuService 
          {
                    /// <summary>
                    /// Sends a chat message.
                    /// </summary>
                    public async Task SendMessageAsync(string roomId, string message, string sender, string type = "text")
                    {
                              EnsureInitialized();
                              await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.sendMessage", roomId, message, sender, type);
                    }

                    /// <summary>
                    /// Updates the messages list.
                    /// </summary>
                    public async Task UpdateMessagesAsync(string roomId, object[] messages)
                    {
                              EnsureInitialized();
                              await _jsRuntime.InvokeVoidAsync("MediaSfuMethods.updateMessages", roomId, messages);
                    }

          }
}

