using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using Supabase.Gotrue;
using System.Buffers.Text;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class RecordingService
          {
                    public ClientWebSocket recordingSocket { get; set; } = new ClientWebSocket() { };

                    public async Task<RecordSessionPacket?> GetWebsocketMessage()
                    {
                              var buffer = new byte[1024 * 4];
                              WebSocketReceiveResult result;
                              using var ms = new MemoryStream();
                              try
                              {
                                        do
                                        {
                                                  result = await recordingSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                                                  // AppLog.Log($"Receive from socket {result.Count} {result.MessageType} {result.EndOfMessage}");
                                                  ms.Write(buffer, 0, result.Count);
                                        }
                                        while (result.EndOfMessage == false);
                                        if (result.MessageType == WebSocketMessageType.Close)
                                        {
                                                  if (IS_RECORDING_COMEPLETE == false)
                                                  {
                                                            AppLog.Log($" Reconnecting  websocket since recording not comeplete , IsMeetingDisconnected: {IsMeetingDisconnected}");

                                                            //await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                                                            if (IsMeetingDisconnected == false)
                                                            {
                                                                      await ConnectWebSocket();
                                                            }
                                                            else
                                                            {
                                                                      if (socketTimer is not null)
                                                                      {
                                                                                AppLog.Log("Socket timer is not null");
                                                                                socketTimer.Stop();
                                                                                socketTimer.Dispose();
                                                                      }
                                                            }
                                                  }
                                                  else
                                                  {
                                                            AppLog.Log($"Stopping timer since record comeplete {HAS_COMPLETED}");
                                                            //  await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                                                            if (HAS_COMPLETED)
                                                            {
                                                                      if (socketTimer is not null)
                                                                      {
                                                                                if (socketTimer.Enabled)
                                                                                {
                                                                                          socketTimer.Stop();
                                                                                }
                                                                                //socketTimer.Dispose();
                                                                                socketTimer.Close();
                                                                                socketTimer.Dispose();
                                                                                recordingSocket.Dispose();

                                                                      }
                                                            }
                                                  }
                                                  // AppLog.Log("Stopping websocket  since recevied close message !");
                                                  // socketTimer?.Stop();
                                                  return null;

                                        }
                                        return JsonSerializer.Deserialize<RecordSessionPacket>(Encoding.UTF8.GetString(ms.ToArray()))!;
                              }
                              catch 
                              {
                                        return null;
                              }
                     
                    }

                    public async Task ConnectWebSocket()
                    {
                              if (recordingSocket.State == WebSocketState.CloseReceived)
                              {
                                        await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                              }
                              if (recordingSocket.State == WebSocketState.None || recordingSocket.State == WebSocketState.Closed || recordingSocket.State == WebSocketState.Aborted)
                              {
                                        recordingSocket = new ClientWebSocket();
                                        var websocketurl = BaseUrl.Contains("https") ? BaseUrl.Replace("http", "ws") : BaseUrl.Replace("http", "ws");
                                        AppLog.Log($"Websocket Url  : {websocketurl}");
                                        try
                                        {
                                                  await recordingSocket.ConnectAsync(new Uri($"{websocketurl}ws?userId={UserId}&recordingId={recordSession.RecordingId}"), CancellationToken.None);//streamsdk-f2geddb7ghh4fabh.canadaeast-01.azurewebsites.net
                                        }
                                        catch (Exception e)
                                        {
                                                  AppLog.Log($"Error connecting websocket {e.Message}");
                                        }
                                        AppLog.Log($"Connected to websocket {recordingSocket.State}");
                              }

                    }

                    public async Task StartRecordingToSocket()
                    {

                              AppLog.Log($"Websocket state 1 : {recordingSocket.State}");
                              await ConnectWebSocket();
                              // await MediaStreamRecorder.Play();
                              //var socketdata = JsonSerializer.Serialize(new RecordSessionPacket { Data = JsonSerializer.Serialize(recordSession), RecordingData = new byte[0], RecordingId = recordSession.RecordingId, UserId = UserId, Message = "StartRecording" });
                              //if(recordingSocket.State==WebSocketState.Open)
                              AppLog.Log($"Websocket state 2 : {recordingSocket.State} Userid:{UserId} MeetingId : {recordSession.MeetingId} ParticipantId : {ParticipantId}");
                              // var message = new RecordSessionPacket{ Data=JsonSerializer.Serialize(new MeetingRecordingStartRequest() { MeetingId = recordSession.MeetingId, UserId = UserId,ParticipantId=ParticipantId }),Message= "StartRecording" };
                              /*
                                 if (RecordConnectionHasConnected == false)
                                 {

                                                     await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);
                                           sock//etConnected = true;
                                 }*/


                    }

                    public async Task CompleteToSocket()
                    {
                              //     await DownloadWebM(RecordingId+"file", BufferManager.GetAllRemaining());
                              var socketdata = JsonSerializer.Serialize(new { Data = Uploadurl,MeetingId=ViewModel.Meeting.Id, RecordingId = recordSession.RecordingId, UserId = UserId, Message = "CompleteRecording" });
                              var trycount = 0;

                              IS_RECORDING_COMEPLETE = true;
                              AppLog.Log($"Websocket  state at comeplete : {recordingSocket.State}");

                              if (recordingSocket.State == WebSocketState.CloseReceived)
                              {
                                        await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                                        recordingSocket = new ClientWebSocket();
                                        await ConnectWebSocket();

                              }
                              AppLog.Log("Sending complete");
                              /* await recordingSocket.SendAsync(
                                         Encoding.UTF8.GetBytes(socketdata),
                                         WebSocketMessageType.Text,
                                         true,
                                         CancellationToken.None
                               );*/
                              await CompleteStreamSession();
                              if (recordingSocket.State == WebSocketState.CloseReceived)
                              {
                                        await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                              }





                              AppLog.Log("Executing complete  ....");
                              //  await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                              localStorage.Clear();
                    }

                    private async Task<bool> CloseStreamUpload()
                    {
                              var httpClient = new HttpClient();
                              var request = new RecordingCompleteRequest { RecordingId = RecordingId };
                              var path = BaseUrl + "api/meetings/recordingstream-close";
                              var content = new StringContent(JsonSerializer.Serialize(request), null, "application/json");
                              var response = await httpClient.PostAsync(path, content);
                              if (response.IsSuccessStatusCode)
                              {

                                        var datacontent = await response.Content.ReadAsStringAsync();

                                        var dataResponse = JsonSerializer.Deserialize<StreamSDKResponse>(datacontent, jsonOptions);

                                        return dataResponse.Status;


                              }
                              else { return false; }
                    }



                    public async Task ContinueStreamSession()
                    {
                              recordSession.IsStarted = true;
                              await StartRecordingToSocket();
                              var message = new RecordSessionPacket { MeetingId = ViewModel.Meeting.Id, Data = JsonSerializer.Serialize(new MeetingRecordingStartRequest() { MeetingId = recordSession.MeetingId, ParticipantId = ParticipantId, RecordingId = recordSession.RecordingId, UserId = UserId }), Message = "StartRecordingStream" };
                              await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);

                    }
                    public async Task StartStreamSession()
                    {
                              if (IS_STREAM_STARTED)
                              {
                                        return;
                              }
                              var message = new RecordSessionPacket { MeetingId = ViewModel.Meeting.Id, Data = JsonSerializer.Serialize(new MeetingRecordingStartRequest() { MeetingId = recordSession.MeetingId, ParticipantId = ParticipantId, RecordingId = recordSession.RecordingId, UserId = UserId }), Message = "StartRecordingStream" };
                              await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);
                              IS_STREAM_STARTED = true;
                    }
                    public async Task CompleteStreamSession()
                    {
                              IS_RECORDING_COMEPLETE = true;
                              await StopRecorder();
                              //await DownloadWebM("recording.webm", data);
                              await UploadStreamSession(recordSession.MeetingId, BufferManager.GetAllRemaining());

                              var message = new RecordSessionPacket { Data = recordSession.MeetingId, RecordingId = recordSession.RecordingId, UserId = UserId, Message = "CompleteRecordingStream" };
                              await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);
                              AppLog.Log("[REC] SENT COMEPLETE STREAM.");

                              if (recordingSocket.State == WebSocketState.Open)
                              {
                                        await recordingSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                              }
                              else
                              {
                                        recordingSocket.Dispose();
                              }
                              if (socketTimer is not null)
                              {
                                        socketTimer?.Stop();
                              }

                              HAS_COMPLETED = true;
                    }
                    public long BYTES_SENT { get; set; } = 0;
                    public async Task UploadStreamSession(string meetingid, byte[] data)
                    {

                              var message = new RecordSessionPacket { Data = meetingid, RecordingData = data, Message = "RecordingStream" };
                              if (recordingSocket.State == WebSocketState.Open)
                              {
                                        //OutputStream.PushChunk(data);
                                        try
                                        {
                                                  await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);
                                                  BYTES_SENT += data.Length;
                                        }
                                        catch { }
                              }
                              else
                              {

                                        try
                                        {
                                                  await recordingSocket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, CancellationToken.None);
                                        }
                                        catch { }
                              }
                    }


          }
}
