
using Microsoft.JSInterop;
using static System.Net.WebRequestMethods;

public class NetworkStatusService : IAsyncDisposable
{
          private readonly IJSRuntime _jsRuntime;
          private  IJSObjectReference JSModule;
          private readonly HttpClient _httpClient;
          private DotNetObjectReference<NetworkStatusService> _dotNetRef;
          private string _popupWindowId = null;
          private string _htmlContent = string.Empty;
          private bool _hasPlayed = false;

          public event Action<bool> OnStatusChanged;

          public NetworkStatusService(IJSRuntime jsRuntime, HttpClient httpClient)
          {
                    _jsRuntime = jsRuntime;
                    _httpClient = httpClient;
          }

          public async Task InitializeAsync()
          {
                    _dotNetRef = DotNetObjectReference.Create(this);
                    JSModule = await _jsRuntime.InvokeAsync<IJSObjectReference>("import","./js/NetworkManager.js");
                    await JSModule.InvokeVoidAsync("networkStatusInterop.initialize", _dotNetRef);
          }

          public async Task<bool> IsOnlineAsync()
          {
                    return await JSModule.InvokeAsync<bool>("networkStatusInterop.isOnline");
          }

          public async Task NotifyDisconnectAsync()
          {
                    if (!_hasPlayed)
                    {
                              await JSModule.InvokeVoidAsync("networkStatusInterop.playDisconnectVoice");
                              _hasPlayed = true;
                    }
          }

          public async Task ReconnectedToInternetAsync()
          {
                    if (_hasPlayed)
                    {
                              await JSModule.InvokeVoidAsync("networkStatusInterop.playConnectedVoice");
                              _hasPlayed = false;
                    }
          }

          public async Task LoadPageAsync(string baseUrl)
          {
                    try
                    {
                              _htmlContent = await _httpClient.GetStringAsync($"{baseUrl}no-internet");
                    }
                    catch
                    {
                              _htmlContent = string.Empty;
                    }
          }

          public async Task<string> LoadHtmlFileAsync(string path)
          {
                    try
                    {
                              return await _httpClient.GetStringAsync(path);
                    }
                    catch
                    {
                              return string.Empty;
                    }
          }

          public async Task StartPopupAsync()
          {
                    await ClosePopupAsync();
                    if (string.IsNullOrWhiteSpace(_htmlContent))
                              return;

                    _popupWindowId = await JSModule.InvokeAsync<string>("networkStatusInterop.createPopup", _htmlContent);
          }

          public async Task ClosePopupAsync()
          {
                    if (!string.IsNullOrEmpty(_popupWindowId))
                    {
                              await JSModule.InvokeVoidAsync("networkStatusInterop.closePopup", _popupWindowId);
                              _popupWindowId = null;
                    }
          }

          [JSInvokable]
          public void OnOnline()
          {
                    OnStatusChanged?.Invoke(true);
                    _ = ReconnectedToInternetAsync();
          }

          [JSInvokable]
          public void OnOffline()
          {
                    OnStatusChanged?.Invoke(false);
                    _ = NotifyDisconnectAsync();
                    _ = StartPopupAsync();
          }

          public async ValueTask DisposeAsync()
          {
                    await ClosePopupAsync();
                    if (_dotNetRef != null)
                    {
                              await JSModule.InvokeVoidAsync("networkStatusInterop.dispose");
                              _dotNetRef.Dispose();
                    }
          }
}
