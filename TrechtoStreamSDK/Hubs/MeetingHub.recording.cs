using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using StreamingSDK.Application;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TrechtoStreamingSDK.Services.VideoStorage;
using TrechtoStreamSDK.Client.Services;

namespace TrechtoStreamSDK.Hubs
{
          public partial class MeetingHub : Hub
          {
                    private string GenerateRecordingSessionAccessToken(string participantid)
                    {
                              var jwtSettings = Configuration.GetSection("JwtSettings");
                              var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]));
                              var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

                              var claims = new[]
                              {
            new Claim(JwtRegisteredClaimNames.Sub, participantid),

            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.NameIdentifier, participantid),
            new Claim(ClaimTypes.Role, "Client")  // Add any custom claims
        };

                              var token = new JwtSecurityToken(
                                  issuer: jwtSettings["Issuer"],
                                  audience: jwtSettings["Audience"],
                                  claims: claims,
                                  expires: DateTime.UtcNow.AddMinutes(Convert.ToDouble(jwtSettings["ExpiryMinutes"])),
                                  signingCredentials: credentials
                              );

                              return new JwtSecurityTokenHandler().WriteToken(token);
                    }
                    private async Task<MuxUploadResponse> CreateRecordingUpload(string recordingid, string meetingTitle)
                    {
                              HttpClient httpClient = new HttpClient();
                              string muxTokenId = Configuration.GetValue<string>("MUX:MUX_TOKEN_ID");
                              string muxTokenSecret = Configuration.GetValue<string>("MUX:MUX_TOKEN_SECRET");
                              string url = "https://api.mux.com/video/v1/uploads";
                              Console.WriteLine($" Token-Id : {muxTokenId} |  Token-Secret {muxTokenSecret}");
                              var requestData = new
                              {
                                        new_asset_settings = new
                                        {
                                                  id = recordingid,
                                                  playback_policy = new[] { "public" },
                                                  video_quality = "plus",
                                                  max_resolution_tier = "1080p",
                                                   meta = new
                                                   {
                                                             external_id = recordingid,
                                                             title = meetingTitle
                                                   }
                                        },
                                        cors_origin = "https://meet.trecho.in"
                              };

                              string jsonPayload = JsonSerializer.Serialize(requestData);
                              var requestContent = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                              // Add Basic Auth header
                              var authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{muxTokenId}:{muxTokenSecret}"));
                              httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);

                              // Send POST request
                              HttpResponseMessage response = await httpClient.PostAsync(url, requestContent);
                              // Read and display response
                              string responseContent = await response.Content.ReadAsStringAsync();
                              var responseObject = JsonSerializer.Deserialize<MuxUploadResponse>(responseContent);
                              Console.WriteLine($"Response url: {responseContent} , recording id : {recordingid} ");
                              return responseObject;
                    }
                    public async Task RequestRecordingSessionToken(RecordingSessionTokenRequest request) 
                    {
                              await Clients.Caller.SendAsync(ClientMethods.RecordSessionToken, new RecordingSessionTokenResponse { Token = GenerateRecordingSessionAccessToken(request.ParticipantId) });
                    }
                    // Called whenever the recorder's SignalR connection starts or successfully
                    // reconnects. Cancels only a pending disconnect finalizer; it never creates
                    // another upload session and does not perform media work on the caller thread.
                    public Task KeepRecordingSessionAlive(string userId, string meetingId)
                    {
                              RecordSingleton.MarkRecorderConnected(userId, meetingId, Context.ConnectionId);
                              return Task.CompletedTask;
                    }

                    // pagehide/refresh is a best-effort early warning. The server owns finalization,
                    // so an unload does not have to wait for a client-side stop/upload handshake.
                    public Task NotifyRecordingPageExit(string userId, string meetingId)
                    {
                              RecordSingleton.ScheduleFinalizeAfterDisconnect(userId, meetingId, TimeSpan.FromSeconds(15), Context.ConnectionId);
                              return Task.CompletedTask;
                    }

                    public async Task InitiateRecordingSession(RecordingSessionInitiateRequest request)
                    {
                              AppLog.Log($"Checking if User id {request.UserId} {JsonSerializer.Serialize(request)} has recordings of meeting id  {request!.MeetingId}   \n  recording user ids {JsonSerializer.Serialize(RecordSingleton.RecordingSession.Select(x => x.UserId).ToList())} \n recording meeting ids {JsonSerializer.Serialize(RecordSingleton.RecordingSession.Select(x => x.MeetingId).ToList())} ");
                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x => x.UserId == request.UserId && request.MeetingId == x.MeetingId && !x.IsOnComplete);
                              if (session is not null)
                              {
                                        RecordSingleton.CancelDisconnectFinalization(request.UserId, request.MeetingId);
                                        AppLog.Log("Finalizing the previous recording before creating a new upload session.");
                                        session.IsOnComplete = true;
                                        session.HasReceivedComplete = true;
                              }
                              var recordid = Guid.NewGuid().ToString();
                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              var uploadresponse = await CreateRecordingUpload(recordid, meeting.Title);
                              var recording = new MeetingRecordingEntity { Id = recordid, MeetingId = request.MeetingId, PassCode = meeting.PassCode, StartTime = DateTime.UtcNow, RecordingParticipantId = request.ParticipantId, Title = meeting.Title, State = RecordingStatus.ONGOING, VideoUrl = uploadresponse.Data.Url, UploadId = uploadresponse.Data.Id };
                              AppLog.Log($"recording : {JsonSerializer.Serialize(recording)}");
                              await MeetingsRepository.AddMeetingRecording(recording);
                              await RecordSingleton.StartRecordingSession(request.MeetingId, recordid, request.UserId, uploadresponse.Data.Url, Context.ConnectionId);
                              await Clients.Caller.SendAsync("StartStream");
                              //  var message = JsonSerializer.Serialize(new RecordSessionPacket { Message = "RecordingStarted" });
                              //var message_data = Encoding.UTF8.GetBytes(message);
                              // await websocket.SendAsync(message_data, WebSocketMessageType.Text, true, CancellationToken.None);
                    }
                    public Task CompleteRecordingSession(RecordingSessionCompleteRequest request)
                    {
                              RecordSingleton.CancelDisconnectFinalization(request.UserId, request.MeetingId);
                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x => x.UserId == request.UserId && x.MeetingId == request.MeetingId && !x.IsOnComplete);
                              if (session is not null)
                              {
                                        session.IsOnComplete = true;
                                        session.HasReceivedComplete = true;
                                        session.ExplicitlyCompleted = true;
                                        session.RecorderActive = false;
                                        Console.WriteLine($"Completed stream for user id {request.UserId}, meeting {request.MeetingId}, reported bytes {request.SessionDataSize}, server received bytes {session.SessionReceivedSize}.");
                              }
                              else
                              {
                                        AppLog.Log($"[REC] CompleteRecordingSession found no active session for user {request.UserId}, meeting {request.MeetingId}.");
                              }
                              return Task.CompletedTask;
                    }
                    public async Task StreamRecording(RecordingChunk chunk)
                    {
                              var userid = Context.UserIdentifier;
                              // A reconnect can race the server's disconnect finalizer. Accept late,
                              // already-buffered chunks into the same session if it was only finalized
                              // by the disconnect grace timer. Never revive an explicitly stopped session.
                              var session = RecordSingleton.RecordingSession.FirstOrDefault(x =>
                                        x.MeetingId == chunk.MeetingId && !x.ExplicitlyCompleted &&
                                        (x.IsOnComplete || !string.IsNullOrWhiteSpace(x.RecordingId)));
                              if (session is not null && session.IsOnComplete && !session.ExplicitlyCompleted)
                              {
                                        RecordSingleton.MarkRecorderConnected(session.UserId, session.MeetingId, Context.ConnectionId);
                              }
                              if (session is null || session.IsOnComplete)
                              {
                                        AppLog.Log($"[REC] Ignoring recording chunk because no active session exists for meeting {chunk.MeetingId}.");
                                        await Clients.Caller.SendAsync("RecordingSessionUnavailable");
                                        return;
                              }

                              var data = Convert.FromBase64String(chunk.Data);
                              if (session.LastChunkId == chunk.ChunkIdentifier)
                              {
                                        AppLog.Log($"Duplicate chunk received for meeting {session.MeetingId} by userid {userid}, {data.LongLength} bytes already saved.");
                                        await Clients.Caller.SendAsync("StreamSuccess", data.LongLength);
                                        return;
                              }

                              session.LastChunkId = chunk.ChunkIdentifier;
                              session.RecorderActive = true;
                              session.MediaBuffer.PushChunk(data);
                              session.SessionReceivedSize += data.LongLength;
                              await Clients.Caller.SendAsync("StreamSuccess", data.LongLength);
                              /*session!.IsOnComplete = true;
                              session!.HasReceivedComplete = true;*/

                    } 
          }
}
