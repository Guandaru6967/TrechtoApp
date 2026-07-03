using System.Net.WebSockets;

namespace TrechtoStreamingSDK.Services
{
          public interface IRecordingSessionWebSocketHandler
          {
                    public Task HandleAsync(HttpContext context, WebSocket webSocket);
          }
}
