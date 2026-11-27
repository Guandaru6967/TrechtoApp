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
using TrechtoStreamingSDK.Services;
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
                    public async Task RequestRecordingSessionToken(RecordingSessionTokenRequest request) 
                    {
                              await Clients.Caller.SendAsync(ClientMethods.RecordSessionToken, new RecordingSessionTokenResponse { Token = GenerateRecordingSessionAccessToken(request.ParticipantId) });
                    }
                    // Called whenever the recorder's SignalR connection starts or successfully
                    // reconnects. Cancels only a pending disconnect finalizer; it never creates
                    // another upload session and does not perform media work on the caller thread.
                    public async Task KeepRecordingSessionAlive(string userId, string meetingId, string participantId = "")
                    {
                              await RecordSingleton.RecoverPendingProviderSessionsAsync();
                              await RecordSingleton.MarkRecorderConnectedAsync(userId, meetingId, Context.ConnectionId, participantId);
                    }

                    // pagehide/refresh is a best-effort early warning. The server owns finalization,
                    // so an unload does not have to wait for a client-side stop/upload handshake.
                    public Task NotifyRecordingPageExit(string userId, string meetingId, string participantId = "")
                    {
                              RecordSingleton.ScheduleFinalizeAfterDisconnect(userId, meetingId, TimeSpan.FromSeconds(15), Context.ConnectionId, participantId);
                              return Task.CompletedTask;
                    }

                    // A complete browser refresh destroys the old MediaRecorder, but the
                    // server-side recording session and acknowledged media remain recoverable.
                    // This endpoint only rebinds that session; it deliberately never creates
                    // a replacement recording when no recoverable session exists.
                    public async Task<bool> TryResumeRecordingSession(RecordingSessionInitiateRequest request, string recorderEpochId = "")
                    {
                              if (request is null || string.IsNullOrWhiteSpace(request.MeetingId) ||
                                        (string.IsNullOrWhiteSpace(request.UserId) && string.IsNullOrWhiteSpace(request.ParticipantId)))
                                        return false;

                              await RecordSingleton.RecoverPendingProviderSessionsAsync();
                              var activeSession = RecordSingleton.RecordingSession
                                        .Where(x => x.MeetingId == request.MeetingId &&
                                                    (x.UserId == request.UserId || (!string.IsNullOrWhiteSpace(request.ParticipantId) && x.UserId == request.ParticipantId)) &&
                                                    !x.ExplicitlyCompleted && !x.FinalizationUploadStarted &&
                                                    (!x.IsOnComplete || (x.IsDisconnectFinalized && x.DisconnectFinalizedAtUtc.HasValue &&
                                                     DateTime.UtcNow - x.DisconnectFinalizedAtUtc.Value < RecordingSingleton.DisconnectRecoveryWindow)))
                                        .OrderByDescending(x => x.CreatedAtUtc)
                                        .FirstOrDefault();
                              if (activeSession is null) return false;

                              var resumed = await RecordSingleton.MarkRecorderConnectedAsync(activeSession, Context.ConnectionId, recorderEpochId);
                              if (!resumed || activeSession.IsOnComplete || activeSession.FinalizationUploadStarted)
                                        return false;

                              AppLog.Log($"[REC] Recovered existing recording {activeSession.RecordingId} for meeting {request.MeetingId}; provider={activeSession.StorageProviderName}.");
                              await Clients.Caller.SendAsync("StartStream");
                              return true;
                    }

                    public async Task InitiateRecordingSession(RecordingSessionInitiateRequest request, string recorderEpochId = "")
                    {
                              if (request is null || string.IsNullOrWhiteSpace(request.MeetingId) || string.IsNullOrWhiteSpace(request.UserId))
                                        throw new HubException("A meeting ID and recorder user ID are required to start recording.");

                              await RecordSingleton.RecoverPendingProviderSessionsAsync();
                              var activeSession = RecordSingleton.RecordingSession
                                        .Where(x => x.MeetingId == request.MeetingId &&
                                                    (x.UserId == request.UserId || (!string.IsNullOrWhiteSpace(request.ParticipantId) && x.UserId == request.ParticipantId)) &&
                                                    !x.ExplicitlyCompleted && !x.FinalizationUploadStarted &&
                                                    (!x.IsOnComplete || (x.IsDisconnectFinalized && x.DisconnectFinalizedAtUtc.HasValue &&
                                                     DateTime.UtcNow - x.DisconnectFinalizedAtUtc.Value < RecordingSingleton.DisconnectRecoveryWindow)))
                                        .OrderByDescending(x => x.CreatedAtUtc)
                                        .FirstOrDefault();
                              if (activeSession is not null)
                              {
                                        var resumed = await RecordSingleton.MarkRecorderConnectedAsync(activeSession, Context.ConnectionId, recorderEpochId);
                                        if (!resumed || activeSession.IsOnComplete || activeSession.FinalizationUploadStarted)
                                                  throw new HubException("The previous recording has passed its recovery window and is being finalized. Start a new recording after it completes.");

                                        AppLog.Log($"Recording {activeSession.RecordingId} is already active for meeting {request.MeetingId}; reusing the existing recording and rebinding the new recorder connection.");
                                        await Clients.Caller.SendAsync("StartStream");
                                        return;
                              }

                              var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                              if (meeting is null)
                                        throw new HubException("The meeting could not be found.");

                              var recordid = Guid.NewGuid().ToString();
                              var provider = VideoStorageProviders.Current;
                              var uploadTarget = await provider.CreateRecordingAsync(recordid, meeting.Title ?? $"Meeting {meeting.Id}");
                              var recording = new MeetingRecordingEntity
                              {
                                        Id = recordid,
                                        MeetingId = request.MeetingId,
                                        PassCode = meeting.PassCode,
                                        StartTime = DateTime.UtcNow,
                                        RecordingParticipantId = request.ParticipantId,
                                        Title = meeting.Title,
                                        State = RecordingStatus.ONGOING,
                                        VideoUrl = uploadTarget.PlaybackUrl,
                                        UploadId = uploadTarget.UploadId,
                                        AssetId = uploadTarget.AssetId,
                                        PlaybackId = uploadTarget.PlaybackId
                              };

                              var recordingRowSaved = false;
                              try
                              {
                                        await MeetingsRepository.AddMeetingRecording(recording);
                                        recordingRowSaved = true;
                                        var started = await RecordSingleton.TryStartRecordingSessionAsync(request.MeetingId, recordid, request.UserId, uploadTarget, Context.ConnectionId, meeting.Title, recorderEpochId);
                                        if (!started)
                                                  throw new HubException("A recording session is already active for this meeting. Reconnect to the existing recording instead of starting another one.");
                              }
                              catch
                              {
                                        if (recordingRowSaved)
                                        {
                                                  try { await MeetingsRepository.DeleteMeetingRecording(recordid); }
                                                  catch (Exception cleanupException) { logger.LogError(cleanupException, "Could not remove orphaned recording row {RecordingId}.", recordid); }
                                        }

                                        var providerAssetId = provider.Name.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase)
                                                  ? uploadTarget.VideoId
                                                  : uploadTarget.AssetId;
                                        if (!string.IsNullOrWhiteSpace(providerAssetId))
                                        {
                                                  try { await provider.DeleteAsync(providerAssetId); }
                                                  catch (Exception cleanupException) { logger.LogError(cleanupException, "Could not remove orphaned {Provider} recording asset {AssetId}.", provider.Name, providerAssetId); }
                                        }
                                        throw;
                              }

                              AppLog.Log($"Started {provider.Name} recording {recordid} for meeting {request.MeetingId}.");
                              await Clients.Caller.SendAsync("StartStream");
                    }
                    public async Task CompleteRecordingSession(RecordingSessionCompleteRequest request, string participantId = "")
                    {
                              // The session service owns the completion transition. Do not set
                              // completion flags here: chunk persistence, reconnect and finalization
                              // all serialize through the same IncomingChunkGate.
                              var session = RecordSingleton.RecordingSession
                                        .Where(x => x.MeetingId == request.MeetingId &&
                                                    (x.UserId == request.UserId || (!string.IsNullOrWhiteSpace(participantId) && x.UserId == participantId)) &&
                                                    !x.ExplicitlyCompleted && !x.FinalizationUploadStarted)
                                        .OrderByDescending(x => x.CreatedAtUtc)
                                        .FirstOrDefault();
                              if (session is not null)
                              {
                                        await RecordSingleton.MarkRecordingCompleteAsync(session);
                                        Console.WriteLine($"Completed stream for user id {request.UserId}, meeting {request.MeetingId}, reported bytes {request.SessionDataSize}, server received bytes {session.SessionReceivedSize}.");
                              }
                              else
                              {
                                        AppLog.Log($"[REC] CompleteRecordingSession found no recoverable active session for user {request.UserId}, meeting {request.MeetingId}.");
                              }
                    }
                    public async Task StreamRecording(RecordingChunk chunk)
                    {
                              var session = RecordSingleton.RecordingSession
                                        .Where(x => x.MeetingId == chunk.MeetingId &&
                                                    !x.ExplicitlyCompleted && !x.FinalizationUploadStarted)
                                        .OrderByDescending(x => x.CreatedAtUtc)
                                        .FirstOrDefault();

                              if (session is not null &&
                                        (session.IsOnComplete || !string.Equals(session.UserConnectionId, Context.ConnectionId, StringComparison.Ordinal)))
                              {
                                        // Page refreshes create a new SignalR connection. Rebind it to
                                        // the existing session before accepting more bytes.
                                        var resumed = await RecordSingleton.MarkRecorderConnectedAsync(
                                                  session.UserId, session.MeetingId, Context.ConnectionId);
                                        if (!resumed) session = null;
                              }

                              if (session is null || session.IsOnComplete || session.FinalizationUploadStarted)
                              {
                                        AppLog.Log($"[REC] Ignoring recording chunk because no recoverable recording session exists for meeting {chunk.MeetingId}.");
                                        await Clients.Caller.SendAsync("RecordingSessionUnavailable");
                                        return;
                              }

                              byte[] data;
                              try
                              {
                                        data = Convert.FromBase64String(chunk.Data);
                              }
                              catch (FormatException)
                              {
                                        AppLog.Log($"[REC] Rejected malformed recording chunk for meeting {chunk.MeetingId}.");
                                        await Clients.Caller.SendAsync("RecordingSessionUnavailable");
                                        return;
                              }

                              var accepted = await RecordSingleton.PersistIncomingChunkAsync(session, data, chunk.ChunkIdentifier);
                              if (!accepted)
                              {
                                        // Do not acknowledge an uncommitted chunk. The browser's
                                        // existing retry queue will resend the same chunk identifier.
                                        AppLog.Log($"[REC] Could not persist chunk {chunk.ChunkIdentifier} for recording {session.RecordingId}; acknowledgement withheld.");
                                        return;
                              }

                              session.RecorderActive = true;
                              await Clients.Caller.SendAsync("StreamSuccess", data.LongLength);
                    } 
          }
}
