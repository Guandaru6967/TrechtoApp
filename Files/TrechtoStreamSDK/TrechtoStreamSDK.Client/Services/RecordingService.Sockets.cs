using StreamingSDK.Application;
using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

/*namespace TrechtoStreamSDK.Client.Services
{
          public partial class RecordingService
          {
                    // WebSocket related methods moved here
                    private async Task ConnectWebSocket()
                    {
                              var wsUrl = BaseUrl.Replace("https", "wss").Replace("http", "ws") + "ws";
                              RecordingSocket = new System.Net.WebSockets.ClientWebSocket();
                              await RecordingSocket.ConnectAsync(new Uri($"{wsUrl}?userId={UserId}&recordingId={RecordSession.RecordingId}"), CancellationToken.None);
                    }

                    private async Task StartStreamSession()
                    {
                              if (IsStreamStarted) return;
                              var request = new StreamingSDK.Application.RequestSchema.MeetingRecordingStartRequest
                              {
                                        MeetingId = RecordSession.MeetingId,
                                        ParticipantId = ParticipantId,
                                        RecordingId = RecordSession.RecordingId,
                                        UserId = UserId
                              };
                              var packet = new RecordSessionPacket
                              {
                                        Message = "StartRecordingStream",
                                        Data = System.Text.Json.JsonSerializer.Serialize(request)
                              };
                              await SendWebSocketMessage(packet);
                              IsStreamStarted = true;
                    }

                    private async Task UploadStreamSession(string meetingId, byte[] data)
                    {
                              var packet = new RecordSessionPacket
                              {
                                        Message = "RecordingStream",
                                        Data = meetingId,
                                        RecordingData = data
                              };
                              await SendWebSocketMessage(packet);
                    }

                    private async Task SendWebSocketMessage(RecordSessionPacket packet)
                    {
                              if (RecordingSocket?.State != WebSocketState.Open) return;
                              var json = JsonSerializer.Serialize(packet, JsonOptions);
                              var bytes = Encoding.UTF8.GetBytes(json);
                              await RecordingSocket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
                    }

                    private async Task<RecordSessionPacket?> ReceiveWebSocketMessage()
                    {
                              var buffer = new byte[4096];
                              var result = await RecordingSocket!.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                              if (result.MessageType == WebSocketMessageType.Close) return null;
                              var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                              return JsonSerializer.Deserialize<RecordSessionPacket>(json, JsonOptions);
                    }
          }
}
*/