
using Sentry.Protocol;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using Supabase.Gotrue;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TrechtoStreamingSDK.Services.VideoStorage;
using TrechtoStreamingSDK.Services.VideoStorage.Providers;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Models;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace TrechtoStreamingSDK.Services
{

          public class RecordingEventArgs : EventArgs
          {
                    public string MeetingId { get; set; } = string.Empty;
                    public string PlaybackId { get; set; } = string.Empty;
          }
          public class DataUplaodEventArgs : EventArgs
          {
                    public long DataAvailable { get; set; } = 0;
          }
          public class ChunkedByteList
          {
                    private readonly List<byte[]> _chunks = new();
                    private readonly object _sync = new();
                    private int _count;

                    public int Count
                    {
                              get
                              {
                                        lock (_sync)
                                        {
                                                  return _count;
                                        }
                              }
                    }

                    public byte[] TakeAll(bool clearAfter = true)
                    {
                              lock (_sync)
                              {
                                        if (_count == 0)
                                                  return System.Array.Empty<byte>();

                                        var result = new byte[_count];
                                        int offset = 0;

                                        foreach (var chunk in _chunks)
                                        {
                                                  Buffer.BlockCopy(chunk, 0, result, offset, chunk.Length);
                                                  offset += chunk.Length;
                                        }

                                        if (clearAfter)
                                        {
                                                  _chunks.Clear();
                                                  _count = 0;
                                        }

                                        return result;
                              }
                    }

                    public void Clear()
                    {
                              lock (_sync)
                              {
                                        _chunks.Clear();
                                        _count = 0;
                              }
                    }

                    public void AddRange(byte[] data)
                    {
                              if (data.Length == 0)
                                        return;

                              lock (_sync)
                              {
                                        _chunks.Add(data);
                                        _count += data.Length;
                              }
                    }

                    public byte[] Peek(int n)
                    {
                              lock (_sync)
                              {
                                        if (n < 0 || n > _count)
                                                  throw new ArgumentOutOfRangeException(nameof(n));

                                        var result = new byte[n];
                                        int copied = 0;
                                        for (int index = 0; copied < n; index++)
                                        {
                                                  var chunk = _chunks[index];
                                                  int toCopy = Math.Min(chunk.Length, n - copied);
                                                  Buffer.BlockCopy(chunk, 0, result, copied, toCopy);
                                                  copied += toCopy;
                                        }
                                        return result;
                              }
                    }

                    public void RemovePrefix(int n)
                    {
                              lock (_sync)
                              {
                                        if (n < 0 || n > _count)
                                                  throw new ArgumentOutOfRangeException(nameof(n));

                                        int remaining = n;
                                        while (remaining > 0)
                                        {
                                                  var current = _chunks[0];
                                                  int toRemove = Math.Min(current.Length, remaining);
                                                  if (toRemove < current.Length)
                                                            _chunks[0] = current[toRemove..];
                                                  else
                                                            _chunks.RemoveAt(0);
                                                  remaining -= toRemove;
                                        }
                                        _count -= n;
                              }
                    }

                    public byte[] Take(int n)
                    {
                              var result = Peek(n);
                              RemovePrefix(n);
                              return result;
                    }
          }
          
          public class ListChunkBuffer
          {


                    //  public List<byte> listbuffer { get; set; } = new List<byte>();
                    public ChunkedByteList listbuffer { get; set; } = new ChunkedByteList();
                    public const int CHUNK_SIZE = 1024 * 512; // 1MB
                    public void ClearAll()
                    {
                              listbuffer.Clear();
                    }
                    public long DataAvailable()
                    {
                              //Console.WriteLine($"Get ChunkBuffer hash code {GetHashCode()}");
                              return listbuffer.Count;
                    }
                    public bool IsDataAvailable { get => DataAvailable() > 0; }

                    public void PushChunk(byte[] data)
                    {

                              Stopwatch watch = Stopwatch.StartNew();
                              listbuffer.AddRange(data);
                              watch.Stop();
                              //   Console.WriteLine($"Executing AddRange()  took  {watch.ElapsedMilliseconds}ms");

                    }

                    /*public byte[] GetNextChunk()
                    {
                              
                              int count = Math.Min(CHUNK_SIZE, listbuffer.Count);

                              byte[] chunk = new byte[count];
                           //   Console.WriteLine($"Version : {typeof(List<>).Assembly.GetName().Version}");
                              listbuffer.CopyTo(0, chunk, 0, count);

                              Stopwatch watch = Stopwatch.StartNew();
                              listbuffer.RemoveRange(0, count);
                              watch.Stop();
                             // Console.WriteLine($"Executing AddRange()  took  {watch.ElapsedMilliseconds}ms");
                              return chunk;
                    }

                    public byte[] GetAllRemaining()
                    {
                         
                              var data= listbuffer.ToArray();
                              listbuffer.Clear();
                              return data;
                    }*/

                    public byte[] GetAllRemaining()
                    {
                              return listbuffer.TakeAll();
                    }
                    public byte[] PeekAll()
                    {
                              return listbuffer.Peek(listbuffer.Count);
                    }
                    public byte[] GetNextChunk()
                    {
                              return listbuffer.Take(CHUNK_SIZE);
                    }
                    public byte[] PeekNextChunk()
                    {
                              return listbuffer.Peek(CHUNK_SIZE);
                    }
                    public void DiscardUploadedChunk(int length)
                    {
                              listbuffer.RemovePrefix(length);
                    }

                    /*     public byte[] GetChunk() 
                         {
                                   var chunksize = (256 * 1024);
                                   var dataCount = listbuffer.Count/ chunksize;
                                   int count = Math.Min(dataCount*chunksize, listbuffer.Count);

                                   byte[] chunk = new byte[count];
                                   //   Console.WriteLine($"Version : {typeof(List<>).Assembly.GetName().Version}");
                                   listbuffer.CopyTo(0, chunk, 0, count);

                                   Stopwatch watch = Stopwatch.StartNew();
                                   listbuffer.RemoveRange(0, count);
                                   watch.Stop();
                                   // Console.WriteLine($"Executing AddRange()  took  {watch.ElapsedMilliseconds}ms");
                                   return chunk;
                         }*/

          }


          public class RecordSessionProtocol
          {
                    public const string ProtocolName = "RecordSessionProtocol";
                    public const string ProtocolVersion = "1.0.0";
                    public const string Completed = "";
                    public const string Started = "";
                    public const string Update = "";
                    public const string Paused = "";
          }

          public class RecordSession
          {
                    public string LastChunkId { get; set; } = string.Empty;
                    public ListChunkBuffer MediaBuffer { get; set; } = new ListChunkBuffer();
                    public string Id { get; set; } = Guid.NewGuid().ToString();
                    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
                    public long SessionDataSize { get; set; } = 0;
                    public long SessionReceivedSize { get; set; } = 0;
                    public string UserConnectionId { get; set; } = string.Empty;
                    public bool IsOnComplete { get; set; } = false;
                    public string RecordingId { get; set; } = string.Empty;
                    public long LastUploadLength { get; set; } = 0;
                    public string UploadPath { get; set; } = string.Empty;
                    public string StorageProviderName { get; set; } = "Mux";
                    public string BunnyVideoId { get; set; } = string.Empty;
                    public string BunnyLibraryId { get; set; } = string.Empty;
                    // Bunny stores every browser MediaRecorder generation in a separate
                    // WebM segment. A full page refresh creates a new recorder generation;
                    // automatic SignalR reconnects keep using the current generation.
                    public string BunnyRecorderEpochId { get; set; } = string.Empty;
                    public int BunnySegmentIndex { get; set; } = 0;
                    public long BunnyCurrentSegmentLength { get; set; } = 0;
                    public string SpoolFilePath { get; set; } = string.Empty;
                    public string TusUploadUrl { get; set; } = string.Empty;
                    public long TusAuthorizationExpire { get; set; } = 0;
                    public long TusUploadOffset { get; set; } = 0;
                    public long SpoolLength { get; set; } = 0;
                    // Bunny's prepared TUS source is stored beside the original durable WebM.
                    // Its deterministic path is reconstructed from RecordingId after a restart.
                    public long PreparedUploadLength { get; set; } = 0;
                    public string PreparedUploadContentType { get; set; } = string.Empty;
                    public bool TusUploadComplete { get; set; } = false;
                    public string RecordingTitle { get; set; } = string.Empty;
                    public SemaphoreSlim StorageGate { get; } = new(1, 1);
                    public SemaphoreSlim IncomingChunkGate { get; } = new(1, 1);
                    public bool IsDisconnectFinalized { get; set; } = false;
                    public DateTime? DisconnectFinalizedAtUtc { get; set; }
                    public bool FinalizationUploadStarted { get; set; } = false;
                    public DateTime? NextProviderRetryAtUtc { get; set; }
                    // Permanent local-media failures must not be retried every background cycle.
                    // The Bunny provider persists these fields in its manifest and retains the spool.
                    public bool ProviderFinalizationBlocked { get; set; } = false;
                    public string ProviderFinalizationError { get; set; } = string.Empty;
                    public DateTime? ProviderFinalizationBlockedAtUtc { get; set; }
                    public string filesession { get; set; } = Guid.NewGuid().ToString();
                    public bool RecorderActive { get; set; } = false;
                    public string UserId { get; set; } = string.Empty;
                    public string MeetingId { get; set; } = string.Empty;
                    public bool HasReceivedComplete { get; set; } = false;
                    // Distinguish an explicit user stop from the temporary disconnect timeout.
                    // A reconnect may revive a disconnect-finalized session while it is still retained.
                    public bool ExplicitlyCompleted { get; set; } = false;
                    public bool HasData { get => MediaBuffer.DataAvailable() > 0; }
          }
          public class MeetingRecordingEventArgs : EventArgs
          {
                    public string MeetingId { get; set; } = string.Empty;
          }
          public class RecordingSingleton
          {
                    // Reuse connections across chunk PUTs; creating an HttpClient per chunk
                    // repeatedly pays connection/TLS setup costs and can exhaust sockets.
                    private static readonly HttpClient RecordingUploadClient = new HttpClient
                    {
                              Timeout = TimeSpan.FromMinutes(5)
                    };

                    public ConcurrentBag<RecordSession> RecordingSession { get; set; } = new ConcurrentBag<RecordSession>() { };
                    private readonly IVideoStorageProviderFactory _videoStorageProviders;
                    private readonly SemaphoreSlim _sessionCreationGate = new(1, 1);
                    private readonly SemaphoreSlim _providerRecoveryGate = new(1, 1);
                    private bool _providerRecoveryCompleted;
                    public static readonly TimeSpan DisconnectRecoveryWindow = TimeSpan.FromMinutes(2);

                    //public List<RecordStreamProcessor> RecordProcesses { get; set; } = new List<RecordStreamProcessor>();

                    public List<Thread> UploadThreads = new List<Thread>();

            
                    public event EventHandler<MeetingRecordingEventArgs> OnMeetingStreamComplete;

                    // A full page exit should finalize the last server-acknowledged media,
                    // but a short SignalR reconnect must not split the recording. The timer
                    // runs asynchronously and is cancelled by KeepRecordingSessionAlive.
                    private readonly object _disconnectFinalizerSync = new();
                    private readonly Dictionary<string, CancellationTokenSource> _disconnectFinalizers = new(StringComparer.Ordinal);
                    private static readonly TimeSpan DisconnectFinalizeGracePeriod = TimeSpan.FromSeconds(60);

                    public RecordingSingleton(IVideoStorageProviderFactory videoStorageProviders)
                    {
                              _videoStorageProviders = videoStorageProviders;
                              Directory.CreateDirectory("Recordings");
                            //  FFmpeg.AutoGen.ffmpeg.RootPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg");

                              //   avdevice_register_all();
                    }

                    public async Task StartRecordingSession(string meetingid, string recordingid, string userid, VideoUploadTarget uploadTarget, string connectionid = "", string recordingTitle = "")
                    {
                              await TryStartRecordingSessionAsync(meetingid, recordingid, userid, uploadTarget, connectionid, recordingTitle);
                    }

                    public async Task<bool> TryStartRecordingSessionAsync(string meetingid, string recordingid, string userid, VideoUploadTarget uploadTarget, string connectionid = "", string recordingTitle = "", string recorderEpochId = "")
                    {
                              if (uploadTarget is null)
                                        throw new ArgumentNullException(nameof(uploadTarget));

                              await _sessionCreationGate.WaitAsync();
                              try
                              {
                                        if (RecordingSession.Any(x => x.MeetingId == meetingid && !x.ExplicitlyCompleted &&
                                                  (!x.IsOnComplete || (x.IsDisconnectFinalized && !x.FinalizationUploadStarted &&
                                                   x.DisconnectFinalizedAtUtc.HasValue && DateTime.UtcNow - x.DisconnectFinalizedAtUtc.Value < DisconnectRecoveryWindow))))
                                        {
                                                  AppLog.Log($"A recording session is already active for meeting {meetingid}; not creating duplicate recording {recordingid}.");
                                                  return false;
                                        }

                                        var session = new RecordSession
                                        {
                                                  RecordingId = recordingid,
                                                  CreatedAtUtc = DateTime.UtcNow,
                                                  UploadPath = uploadTarget.UploadUrl,
                                                  StorageProviderName = uploadTarget.Provider,
                                                  BunnyVideoId = uploadTarget.VideoId,
                                                  BunnyLibraryId = uploadTarget.LibraryId,
                                                  BunnyRecorderEpochId = string.IsNullOrWhiteSpace(recorderEpochId) ? Guid.NewGuid().ToString("N") : recorderEpochId,
                                                  SpoolFilePath = uploadTarget.SpoolFilePath,
                                                  RecorderActive = true,
                                                  UserId = userid,
                                                  MeetingId = meetingid,
                                                  UserConnectionId = connectionid,
                                                  RecordingTitle = recordingTitle
                                        };

                                        // Prepare provider-owned state before publishing the session to
                                        // StreamRecording/background processing. A failed spool init
                                        // must never leave a half-initialized active session in the bag.
                                        var provider = _videoStorageProviders.Get(session.StorageProviderName);
                                        try
                                        {
                                                  await provider.InitializeSessionAsync(session);
                                        }
                                        catch
                                        {
                                                  try { await provider.CleanupSessionAsync(session); }
                                                  catch (Exception cleanupException) { AppLog.Log($"[REC] Could not clean failed recording initialization {recordingid}: {cleanupException.Message}"); }
                                                  throw;
                                        }
                                        RecordingSession.Add(session);
                                        Console.WriteLine($"Created {session.StorageProviderName} recording session : {JsonSerializer.Serialize(new { session.RecordingId, session.MeetingId, session.StorageProviderName })}");
                                        return true;
                              }
                              finally
                              {
                                        _sessionCreationGate.Release();
                              }
                    }

                    // Compatibility overload for older callers that already have a Mux upload URL.
                    public Task StartRecordingSession(string meetingid, string recordingid, string userid, string uploadurl, string connectionid = "")
                    {
                              return StartRecordingSession(meetingid, recordingid, userid,
                                        new VideoUploadTarget { Provider = "Mux", UploadUrl = uploadurl, PlaybackUrl = uploadurl },
                                        connectionid);
                    }

                    public async Task<bool> PersistIncomingChunkAsync(RecordSession session, byte[] data, string chunkIdentifier = "")
                    {
                              if (session is null || data is null) return false;
                              await session.IncomingChunkGate.WaitAsync();
                              try
                              {
                                        // Serialize every provider's chunk acceptance with explicit
                                        // stop, disconnect finalization, reconnect and final upload.
                                        if (session.IsOnComplete || session.FinalizationUploadStarted ||
                                                  !RecordingSession.Any(x => ReferenceEquals(x, session)))
                                                  return false;

                                        if (!string.IsNullOrWhiteSpace(chunkIdentifier) &&
                                                  string.Equals(session.LastChunkId, chunkIdentifier, StringComparison.Ordinal))
                                        {
                                                  if (session.StorageProviderName.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase))
                                                  {
                                                            try
                                                            {
                                                                      await _videoStorageProviders.Get(session.StorageProviderName).SaveSessionStateAsync(session);
                                                            }
                                                            catch (Exception ex)
                                                            {
                                                                      AppLog.Log($"[REC] Could not commit duplicate chunk {chunkIdentifier}: {ex.Message}");
                                                                      return false;
                                                            }
                                                  }
                                                  return true;
                                        }

                                        if (session.StorageProviderName.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase))
                                        {
                                                  var provider = _videoStorageProviders.Get(session.StorageProviderName);
                                                  var previousChunkId = session.LastChunkId;
                                                  var previousReceivedSize = session.SessionReceivedSize;
                                                  var previousDataSize = session.SessionDataSize;

                                                  // Prepare the acknowledgement metadata before the provider
                                                  // commits the appended bytes and manifest as one transaction.
                                                  session.LastChunkId = chunkIdentifier ?? string.Empty;
                                                  session.SessionReceivedSize += data.LongLength;
                                                  session.SessionDataSize = session.SessionReceivedSize;
                                                  if (!await provider.AppendChunkAsync(session, data, false))
                                                  {
                                                            session.LastChunkId = previousChunkId;
                                                            session.SessionReceivedSize = previousReceivedSize;
                                                            session.SessionDataSize = previousDataSize;
                                                            return false;
                                                  }
                                        }
                                        else
                                        {
                                                  // Keep Mux's existing in-memory buffer and chunked
                                                  // upload behavior; only serialize appends against stop.
                                                  session.MediaBuffer.PushChunk(data);
                                                  session.SessionReceivedSize += data.LongLength;
                                                  session.SessionDataSize = session.SessionReceivedSize;
                                                  session.LastChunkId = chunkIdentifier ?? string.Empty;
                                        }
                                        return true;
                              }
                              finally
                              {
                                        session.IncomingChunkGate.Release();
                              }
                    }

                    public async Task MarkRecordingCompleteAsync(RecordSession session)
                    {
                              if (session is null) return;
                              await session.IncomingChunkGate.WaitAsync();
                              try
                              {
                                        lock (_disconnectFinalizerSync)
                                        {
                                                  if (session.FinalizationUploadStarted && !session.ExplicitlyCompleted)
                                                            return;
                                                  session.IsOnComplete = true;
                                                  session.HasReceivedComplete = true;
                                                  session.ExplicitlyCompleted = true;
                                                  session.RecorderActive = false;
                                                  session.SessionDataSize = session.SessionReceivedSize;
                                                  if (_disconnectFinalizers.TryGetValue(session.RecordingId, out var pending))
                                                  {
                                                            _disconnectFinalizers.Remove(session.RecordingId);
                                                            pending.Cancel();
                                                            pending.Dispose();
                                                  }
                                        }
                                        await _videoStorageProviders.Get(session.StorageProviderName).SaveSessionStateAsync(session);
                              }
                              finally
                              {
                                        session.IncomingChunkGate.Release();
                              }
                    }

                    // The background uploader and hub recovery share a single-flight scan.
                    // A refreshed meeting must not create a new recording before persisted
                    // Bunny sessions have been restored into this process.
                    public async Task<IReadOnlyList<RecordSession>> RecoverPendingProviderSessionsAsync(CancellationToken cancellationToken = default)
                    {
                              await _providerRecoveryGate.WaitAsync(cancellationToken);
                              try
                              {
                                        if (_providerRecoveryCompleted) return Array.Empty<RecordSession>();
                                        var provider = _videoStorageProviders.Get("BunnyStream");
                                        var recovered = await provider.RecoverPendingSessionsAsync(cancellationToken);
                                        foreach (var session in recovered)
                                        {
                                                  if (!RecordingSession.Any(x => x.RecordingId == session.RecordingId))
                                                            RecordingSession.Add(session);
                                        }
                                        _providerRecoveryCompleted = true;
                                        return recovered;
                              }
                              finally
                              {
                                        _providerRecoveryGate.Release();
                              }
                    }

                    public Task<bool> MarkRecorderConnectedAsync(string userId, string meetingId, string connectionId = "", string participantId = "")
                    {
                              var session = RecordingSession
                                        .Where(x => x.MeetingId == meetingId && !x.ExplicitlyCompleted &&
                                                  (x.UserId == userId || (!string.IsNullOrWhiteSpace(participantId) && x.UserId == participantId)))
                                        .OrderByDescending(x => x.CreatedAtUtc)
                                        .FirstOrDefault();
                              return session is null ? Task.FromResult(false) : MarkRecorderConnectedAsync(session, connectionId);
                    }

                    public async Task<bool> MarkRecorderConnectedAsync(RecordSession session, string connectionId = "", string recorderEpochId = "")
                    {
                              if (session is null) return false;
                              await session.IncomingChunkGate.WaitAsync();
                              try
                              {
                                        lock (_disconnectFinalizerSync)
                                        {
                                                  if (session.ExplicitlyCompleted || session.FinalizationUploadStarted ||
                                                            !RecordingSession.Any(x => ReferenceEquals(x, session)))
                                                            return false;

                                                  if (session.IsDisconnectFinalized && session.DisconnectFinalizedAtUtc.HasValue &&
                                                            DateTime.UtcNow - session.DisconnectFinalizedAtUtc.Value >= DisconnectRecoveryWindow)
                                                            return false;
                                        }

                                        var provider = _videoStorageProviders.Get(session.StorageProviderName);
                                        // A full browser refresh creates a new MediaRecorder and therefore
                                        // a new WebM container. Bunny must start a new durable segment
                                        // rather than append a second EBML header to the previous segment.
                                        // Ordinary SignalR reconnects pass no epoch and remain in the
                                        // existing segment; Mux is unaffected by this optional capability.
                                        if (!string.IsNullOrWhiteSpace(recorderEpochId) &&
                                                  provider is IRecorderEpochAwareVideoStorageProvider epochAwareProvider)
                                        {
                                                  // Do this before cancelling the recovery timer or marking
                                                  // the session live. If segment persistence fails, the old
                                                  // disconnect recovery state remains intact and retryable.
                                                  await epochAwareProvider.BeginRecorderEpochAsync(session, recorderEpochId);
                                        }

                                        lock (_disconnectFinalizerSync)
                                        {
                                                  if (session.ExplicitlyCompleted || session.FinalizationUploadStarted ||
                                                            !RecordingSession.Any(x => ReferenceEquals(x, session)))
                                                            return false;

                                                  // Always update the recorder connection ID, including a
                                                  // page refresh that reconnects before the disconnect timer fires.
                                                  if (!string.IsNullOrWhiteSpace(connectionId))
                                                            session.UserConnectionId = connectionId;
                                                  session.IsOnComplete = false;
                                                  session.HasReceivedComplete = false;
                                                  session.IsDisconnectFinalized = false;
                                                  session.DisconnectFinalizedAtUtc = null;
                                                  session.RecorderActive = true;

                                                  if (_disconnectFinalizers.TryGetValue(session.RecordingId, out var pending))
                                                  {
                                                            _disconnectFinalizers.Remove(session.RecordingId);
                                                            pending.Cancel();
                                                            pending.Dispose();
                                                  }
                                        }

                                        await provider.SaveSessionStateAsync(session);
                                        AppLog.Log($"[REC] Recorder connected for recording {session.RecordingId}; connection ID refreshed, recorder epoch {(string.IsNullOrWhiteSpace(recorderEpochId) ? "preserved" : "verified")}, and pending disconnect finalization cancelled.");
                                        return true;
                              }
                              finally
                              {
                                        session.IncomingChunkGate.Release();
                              }
                    }

                    public async Task<bool> TryBeginFinalizationUploadAsync(RecordSession session, CancellationToken cancellationToken = default)
                    {
                              if (session is null) return false;
                              await session.IncomingChunkGate.WaitAsync(cancellationToken);
                              var claimedHere = false;
                              try
                              {
                                        lock (_disconnectFinalizerSync)
                                        {
                                                  if (!session.IsOnComplete || !RecordingSession.Any(x => ReferenceEquals(x, session)))
                                                            return false;
                                                  if (!session.ExplicitlyCompleted && session.IsDisconnectFinalized &&
                                                            session.DisconnectFinalizedAtUtc.HasValue &&
                                                            DateTime.UtcNow - session.DisconnectFinalizedAtUtc.Value < DisconnectRecoveryWindow)
                                                            return false;
                                                  if (!session.FinalizationUploadStarted)
                                                  {
                                                            session.FinalizationUploadStarted = true;
                                                            claimedHere = true;
                                                  }
                                        }

                                        // Persist the irreversible transition before any TUS resource
                                        // is created or bytes are sent to Bunny. If persistence fails,
                                        // roll back a newly claimed transition so the retry/reconnect
                                        // path is not blocked by an in-memory-only flag.
                                        try
                                        {
                                                  await _videoStorageProviders.Get(session.StorageProviderName).SaveSessionStateAsync(session, cancellationToken);
                                                  return true;
                                        }
                                        catch
                                        {
                                                  if (claimedHere)
                                                  {
                                                            lock (_disconnectFinalizerSync)
                                                                      session.FinalizationUploadStarted = false;
                                                  }
                                                  throw;
                                        }
                              }
                              finally
                              {
                                        session.IncomingChunkGate.Release();
                              }
                    }

                    public void ScheduleFinalizeAfterDisconnect(string userId, string meetingId, TimeSpan? gracePeriod = null, string? connectionId = null, string? participantId = null)
                    {
                              // Prefer the exact recorder connection when one is known. Also accept
                              // the participant ID for older sessions created before UserId was
                              // correctly kept as the stable account identity.
                              var session = RecordingSession.FirstOrDefault(x =>
                                        (x.UserId == userId || (!string.IsNullOrWhiteSpace(participantId) && x.UserId == participantId)) &&
                                        x.MeetingId == meetingId && !x.IsOnComplete &&
                                        (string.IsNullOrWhiteSpace(connectionId) || string.Equals(x.UserConnectionId, connectionId, StringComparison.Ordinal)));
                              if (session is null || string.IsNullOrWhiteSpace(session.RecordingId)) return;

                              var cts = new CancellationTokenSource();
                              var token = cts.Token;
                              lock (_disconnectFinalizerSync)
                              {
                                        // Recheck inside the lock: a successful reconnect may have
                                        // replaced the recorder connection after the lookup above.
                                        if (session.IsOnComplete ||
                                                  (!string.IsNullOrWhiteSpace(connectionId) &&
                                                   !string.Equals(session.UserConnectionId, connectionId, StringComparison.Ordinal)))
                                        {
                                                  cts.Dispose();
                                                  return;
                                        }
                                        if (_disconnectFinalizers.TryGetValue(session.RecordingId, out var previous))
                                        {
                                                  _disconnectFinalizers.Remove(session.RecordingId);
                                                  previous.Cancel();
                                                  previous.Dispose();
                                        }
                                        _disconnectFinalizers[session.RecordingId] = cts;
                              }

                              AppLog.Log($"[REC] Scheduled recording {session.RecordingId} to finalize after a disconnect grace period.");
                              _ = FinalizeAfterDisconnectAsync(session.RecordingId, cts, token, gracePeriod ?? DisconnectFinalizeGracePeriod);
                    }

                    public void CancelDisconnectFinalization(string userId, string meetingId)
                    {
                              var sessions = RecordingSession.Where(x => x.UserId == userId && x.MeetingId == meetingId).ToList();
                              lock (_disconnectFinalizerSync)
                              {
                                        foreach (var session in sessions)
                                        {
                                                  if (_disconnectFinalizers.TryGetValue(session.RecordingId, out var pending))
                                                  {
                                                            _disconnectFinalizers.Remove(session.RecordingId);
                                                            pending.Cancel();
                                                            pending.Dispose();
                                                  }
                                        }
                              }
                    }

                    private async Task FinalizeAfterDisconnectAsync(string recordingId, CancellationTokenSource owner, CancellationToken token, TimeSpan gracePeriod)
                    {
                              RecordSession? completedSession = null;
                              try
                              {
                                        await Task.Delay(gracePeriod, token);
                                        completedSession = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId);
                                        if (completedSession is null) return;

                                        // Serialize the disconnect transition with chunk writes and
                                        // reconnects. Either the new connection wins and cancels this
                                        // finalizer, or this finalizer wins and starts the recovery window.
                                        await completedSession.IncomingChunkGate.WaitAsync(token);
                                        try
                                        {
                                                  lock (_disconnectFinalizerSync)
                                                  {
                                                            if (!_disconnectFinalizers.TryGetValue(recordingId, out var current) || !ReferenceEquals(current, owner))
                                                                      return;
                                                            _disconnectFinalizers.Remove(recordingId);
                                                            if (!RecordingSession.Any(x => ReferenceEquals(x, completedSession)) || completedSession.IsOnComplete) return;
                                                            completedSession.RecorderActive = false;
                                                            completedSession.IsOnComplete = true;
                                                            completedSession.HasReceivedComplete = true;
                                                            completedSession.IsDisconnectFinalized = true;
                                                            completedSession.DisconnectFinalizedAtUtc = DateTime.UtcNow;
                                                            completedSession.SessionDataSize = completedSession.SessionReceivedSize;
                                                            AppLog.Log($"[REC] Finalizing disconnected recording {recordingId} ({completedSession.SessionReceivedSize} acknowledged bytes); recovery remains available for {DisconnectRecoveryWindow.TotalMinutes:0} minutes.");
                                                  }
                                                  await _videoStorageProviders.Get(completedSession.StorageProviderName).SaveSessionStateAsync(completedSession, token);
                                        }
                                        finally
                                        {
                                                  completedSession.IncomingChunkGate.Release();
                                        }
                              }
                              catch (OperationCanceledException) when (token.IsCancellationRequested)
                              {
                                        // A reconnect or explicit stop owns the session now.
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Failed to finalize disconnected recording {recordingId}: {ex.Message}");
                              }
                              finally
                              {
                                        lock (_disconnectFinalizerSync)
                                        {
                                                  if (_disconnectFinalizers.TryGetValue(recordingId, out var current) && ReferenceEquals(current, owner))
                                                            _disconnectFinalizers.Remove(recordingId);
                                        }
                                        owner.Dispose();
                              }
                    }

                    public void RemoveRecordingSession(string recordingId)
                    {
                              
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId && x.IsOnComplete == true);
                              if (session is null) return;
                              Console.WriteLine($"Recording Sessions A {JsonSerializer.Serialize(RecordingSession.Select(x => x.RecordingId))} {session.SessionReceivedSize}/{session.SessionDataSize} : {session.LastUploadLength}");
                              if (session.HasData) return;

                              RecordingSession = new ConcurrentBag<RecordSession>(RecordingSession.Where(x => x.RecordingId != recordingId));
                              Console.WriteLine($"Recording Sessions B {JsonSerializer.Serialize(RecordingSession.Select(x => x.RecordingId))}");
                    }

                    public void PushBlob(byte[] data, string recordingId)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId && x.IsOnComplete);
                              if (session is not null)
                              {
                                        session.MediaBuffer.PushChunk(data);
                                        //session.RecordRTCSession.BufPushChunk(data);
                              }

                    }

                    public async Task UploadVideo(string filename)
                    {

                    }

                    public async Task NextUpload(string recordingid)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingid);
                              if (session is null) return;

                              var provider = _videoStorageProviders.Get(session.StorageProviderName);
                              const int maxChunksPerPass = 8;
                              for (int i = 0; i < maxChunksPerPass; i++)
                              {
                                        if (session.MediaBuffer.DataAvailable() < ListChunkBuffer.CHUNK_SIZE)
                                                  break;

                                        var data = session.MediaBuffer.PeekNextChunk();
                                        bool saved = await provider.AppendChunkAsync(session, data, false);
                                        if (!saved) break;

                                        session.MediaBuffer.DiscardUploadedChunk(data.Length);
                                        if (session.StorageProviderName.Equals("Mux", StringComparison.OrdinalIgnoreCase))
                                                  await WriteToFile(session.RecordingId, data);
                                        session.SessionDataSize = session.LastUploadLength + session.SpoolLength;
                              }
                    }

                    public void SetRecordingComplete(string meetingid)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.MeetingId == meetingid && x.IsOnComplete == false);

                              if (session is not null)
                              {
                                        if (session.IsOnComplete == false)
                                        {
                                                  session.IsOnComplete = true;
                                        }
                              }
                    }

                    public async Task<bool> CompleteUpload(string recordingId)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId);
                              if (session is null) return false;

                              var provider = _videoStorageProviders.Get(session.StorageProviderName);
                              var available = session.MediaBuffer.DataAvailable();
                              if (available > 0)
                              {
                                        var data = session.MediaBuffer.PeekAll();
                                        if (!await provider.AppendChunkAsync(session, data, true))
                                                  return false;
                                        session.MediaBuffer.DiscardUploadedChunk(data.Length);
                                        if (session.StorageProviderName.Equals("Mux", StringComparison.OrdinalIgnoreCase))
                                                  await WriteToFile(session.RecordingId, data);
                              }

                              return await provider.CompleteAsync(session);
                    }
                    public async Task WriteToFile(string sessionid,byte[] data) 
                    {
#if RELEASE
                              return;
#endif
                              await using var file = new FileStream(
sessionid + ".webm",
   FileMode.Append,
   FileAccess.Write
);

                              await file.WriteAsync(data);
                    }
                    public async Task ClearUpload(string recordingId)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId);
                              if (session is null) return;
                              var provider = _videoStorageProviders.Get(session.StorageProviderName);
                              var data = session.MediaBuffer.GetAllRemaining();
                              if (data.Length == 0) return;
                              if (await provider.AppendChunkAsync(session, data, false))
                              {
                                        session.SessionDataSize = session.LastUploadLength + session.SpoolLength;
                                        await provider.SaveSessionStateAsync(session);
                              }
                              else
                              {
                                        session.MediaBuffer.PushChunk(data);
                              }
                    }



          }

          public class RecordingBackgroundService : BackgroundService
          {
                    private RecordingSingleton RecordingSessService { get; set; }
                    private readonly ILogger<RecordingBackgroundService> _logger;

                    IMeetingsRepository MeetingsRepository { get; set; }

                    IConfiguration Configuration { get; set; }

                    IHubConnectionService HubConnService { get; set; }
                    private readonly IVideoStorageProviderFactory _videoStorageProviders;

                    public RecordingBackgroundService(RecordingSingleton service, IMeetingsRepository meetingrepo, IConfiguration configuration, IHubConnectionService hubConnService, IVideoStorageProviderFactory videoStorageProviders, ILogger<RecordingBackgroundService> logger)
                    {
                              RecordingSessService = service;
                              MeetingsRepository = meetingrepo;
                              Configuration = configuration;
                              HubConnService = hubConnService;
                              _videoStorageProviders = videoStorageProviders;
                              _logger = logger;
                              /// throw new Exception("");
                    }
                   
                    public void GetRecordedMeetings()
                    {

                    }
                    public long CHUNK_SIZE = 1024 * 1024 * 2;

                    // This runs in the background when the host starts
                    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
                    {
                              try
                              {
                                        await RecordingSessService.RecoverPendingProviderSessionsAsync(stoppingToken);
                              }
                              catch (Exception ex)
                              {
                                        _logger.LogError(ex, "Failed to recover pending Bunny Stream recordings at startup.");
                              }
                              RecordingSessService.OnMeetingStreamComplete += RecordingSessServiceOnMeetingStreamComplete;
                              try
                              {
                                        while (!stoppingToken.IsCancellationRequested)
                                        {
                                                  foreach (var session in RecordingSessService.RecordingSession.ToArray())
                                                  {
                                                            try
                                                            {
                                                                      if (session.ProviderFinalizationBlocked)
                                                                                continue;

                                                                      if (session.IsOnComplete)
                                                                      {
                                                                                if (session.NextProviderRetryAtUtc.HasValue && session.NextProviderRetryAtUtc.Value > DateTime.UtcNow)
                                                                                          continue;
                                                                                if (!await RecordingSessService.TryBeginFinalizationUploadAsync(session, stoppingToken))
                                                                                          continue;
                                                                                if (session.MediaBuffer.DataAvailable() >= ListChunkBuffer.CHUNK_SIZE)
                                                                                {
                                                                                          await RecordingSessService.NextUpload(session.RecordingId);
                                                                                          continue;
                                                                                }

                                                                                bool uploaded = await RecordingSessService.CompleteUpload(session.RecordingId);
                                                                                if (!uploaded)
                                                                                {
                                                                                          if (session.ProviderFinalizationBlocked)
                                                                                                    continue;
                                                                                          // Providers may request a longer backoff for permanent/expired
                                                                                          // upload resources. Keep that value instead of overwriting it.
                                                                                          if (!session.NextProviderRetryAtUtc.HasValue || session.NextProviderRetryAtUtc.Value <= DateTime.UtcNow)
                                                                                                    session.NextProviderRetryAtUtc = DateTime.UtcNow.AddSeconds(5);
                                                                                          _logger.LogWarning("Final recording upload failed for recording {RecordingId}; next retry is scheduled for {RetryAtUtc}.", session.RecordingId, session.NextProviderRetryAtUtc);
                                                                                          continue;
                                                                                }
                                                                                session.NextProviderRetryAtUtc = null;

                                                                                if (!string.IsNullOrEmpty(session.RecordingId))
                                                                                {
                                                                                          var recording = await MeetingsRepository.GetMeetingRecording(session.RecordingId);
                                                                                          if (recording is not null)
                                                                                          {
                                                                                                    recording.EndTime = DateTime.UtcNow;
                                                                                                    recording.State = RecordingStatus.COMPLETE;
                                                                                                    await MeetingsRepository.UpdateMeetingRecording(recording);
                                                                                          }
                                                                                }

                                                                                await _videoStorageProviders.Get(session.StorageProviderName).CleanupSessionAsync(session, stoppingToken);
                                                                                RecordingSessService.RemoveRecordingSession(session.RecordingId);
                                                                                continue;
                                                                      }

                                                                      if (session.MediaBuffer.DataAvailable() >= ListChunkBuffer.CHUNK_SIZE)
                                                                      {
                                                                                await RecordingSessService.NextUpload(session.RecordingId);
                                                                      }
                                                            }
                                                            catch (Exception exception)
                                                            {
                                                                      _logger.LogError(exception, "Recording background processing failed for recording {RecordingId} in meeting {MeetingId}; processing will retry.", session.RecordingId, session.MeetingId);
                                                            }
                                                  }

                                                  await Task.Delay(TimeSpan.FromMilliseconds(100), stoppingToken);
                                        }
                              }
                              catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                              {
                              }
                              finally
                              {
                                        RecordingSessService.OnMeetingStreamComplete -= RecordingSessServiceOnMeetingStreamComplete;
                              }
                    }

                    private async Task MuxAssetDelete(string assetid)
                    {
                              HttpClient httpClient = new HttpClient();
                              string muxTokenId = Configuration.GetValue<string>("MUX:MUX_TOKEN_ID");
                              string muxTokenSecret = Configuration.GetValue<string>("MUX:MUX_TOKEN_SECRET");
                              // Add Basic Auth header
                              var authHeader = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{muxTokenId}:{muxTokenSecret}"));
                              httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authHeader);
                              var response = await httpClient.DeleteAsync($"https://api.mux.com/video/v1/assets/{assetid}");
                              if (response.IsSuccessStatusCode)
                              {
                                        Console.WriteLine($"Deleted asset  of id  {assetid}");
                              }
                    }

                    private async void RecordingOnRecordingFormatComeplete(object? sender, RecordingEventArgs e)
                    {
                              var recordings = await MeetingsRepository.GetMeetingRecordingByMeetingId(e.MeetingId);

                              var recording = recordings.Where(x => x.PlaybackId == e.PlaybackId).FirstOrDefault();

                              await MuxAssetDelete(recording.AssetId);

                              await MeetingsRepository.DeleteMeetingRecording(recording.Id);

                    }

                    private async void RecordingSessServiceOnMeetingStreamComplete(object? sender, MeetingRecordingEventArgs e)
                    {
                              var recordings = MeetingsRepository.GetMeetingRecordingByMeetingId(e.MeetingId);

                              await MeetingsRepository.DeleteMeetingRecording(e.MeetingId);
                    }
          }
          /// <summary>
          /// 
          /// </summary>
          /// 
          [Obsolete("This is no longer needed.")]
          public class RecordingSessionService : IRecordingSessionWebSocketHandler
          {
                    private RecordingSingleton RecordService { get; set; }
                    private readonly IVideoStorageProviderFactory _videoStorageProviders;

                    public ListChunkBuffer BufferManager { get; set; } = new ListChunkBuffer();

                    IMeetingsRepository MeetingsRepository { get; set; }
                    //  List<byte> TestData { get; set; } = new List<byte>(); 
                    private long CHUNKSIZE = 1024 * 256 * 2;

                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="hubConnectionService"></param>
                    /// <param name="logger"></param>
                    public RecordingSessionService(RecordingSingleton recordService, IMeetingsRepository meetingsRepository, IVideoStorageProviderFactory videoStorageProviders)
                    {
                              RecordService = recordService;
                              MeetingsRepository = meetingsRepository;
                              _videoStorageProviders = videoStorageProviders;
                    }
                    
                    public long ReceviedData = 0;
                    
                    public async Task HandleRecordingStream(WebSocket websocket, RecordSessionPacket packetmessage)
                    {
                              if (packetmessage.Message == "StartRecordingStream")
                              {
                                        var request = JsonSerializer.Deserialize<MeetingRecordingStartRequest>(packetmessage.Data);
                                        AppLog.Log($"Checking if User id {packetmessage.UserId} {JsonSerializer.Serialize(packetmessage)} has recordings of meeting id  {packetmessage!.MeetingId}   \n  recording user ids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.UserId).ToList())} \n recording meeting ids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.MeetingId).ToList())} ");
                                        var session = RecordService.RecordingSession.FirstOrDefault(x => x.UserId == packetmessage.UserId && packetmessage!.MeetingId == x.MeetingId);
                                        if (session is not null && !session.ExplicitlyCompleted && !session.FinalizationUploadStarted)
                                                  throw new InvalidOperationException($"A recording session is already active for meeting {packetmessage.MeetingId}.");
                                        var recordid = Guid.NewGuid().ToString();
                                        var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                                        if (meeting is null)
                                                  throw new InvalidOperationException($"Meeting {request.MeetingId} could not be found.");

                                        var provider = _videoStorageProviders.Current;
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
                                        AppLog.Log($"recording : {JsonSerializer.Serialize(recording)}");
                                        await MeetingsRepository.AddMeetingRecording(recording);
                                        var started = await RecordService.TryStartRecordingSessionAsync(request.MeetingId, recordid, request.UserId, uploadTarget);
                                        if (!started)
                                        {
                                                  await MeetingsRepository.DeleteMeetingRecording(recordid);
                                                  var assetId = provider.Name.Equals("BunnyStream", StringComparison.OrdinalIgnoreCase) ? uploadTarget.VideoId : uploadTarget.AssetId;
                                                  if (!string.IsNullOrWhiteSpace(assetId))
                                                            await provider.DeleteAsync(assetId);
                                                  throw new InvalidOperationException($"A recording session is already active for meeting {request.MeetingId}.");
                                        }

                                        var message = JsonSerializer.Serialize(new RecordSessionPacket { Message = "RecordingStarted" });
                                        var message_data = Encoding.UTF8.GetBytes(message);
                                        await websocket.SendAsync(message_data, WebSocketMessageType.Text, true, CancellationToken.None);
                              }
                              else if (packetmessage.Message == "CompleteRecordingStream")
                              {
                                        var session = RecordService.RecordingSession.FirstOrDefault(x => x.UserId == packetmessage.UserId && x.MeetingId == packetmessage.MeetingId);
                                        Console.WriteLine($"Completing stream for user id {packetmessage.UserId} meeting id : {packetmessage.MeetingId}  total size : {packetmessage.Data} \n existing meeting ids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.MeetingId).ToList())} \n existing userids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.UserId).ToList())}........");
                                        if (session is not null)
                                        {
                                                  await RecordService.MarkRecordingCompleteAsync(session);
                                                  Console.WriteLine($"Completed stream for user id {packetmessage.UserId} {packetmessage.MeetingId}........");
                                        }


                              }
                  
                              else if (packetmessage.Message == "CheckCompleteRecordingStream")
                              {
                                        var session = RecordService.RecordingSession.FirstOrDefault(x => x.UserId == packetmessage.UserId && x.MeetingId == packetmessage.MeetingId);
                                        if (session is not null) 
                                        {

                                                  session.SessionDataSize = Convert.ToInt64(packetmessage.Data);
                                                  if (session!.SessionReceivedSize == Convert.ToInt64(packetmessage.Data))
                                                  {
                                                            var response = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Message = "Complete" }));
                                                            await websocket.SendAsync(new ArraySegment<byte>(response), WebSocketMessageType.Text, true, CancellationToken.None);//await websocket.SendAsync();
                                                  }
                                                  else 
                                                  {
                                                            var response = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Message = "Incomplete" }));
                                                            await websocket.SendAsync(new ArraySegment<byte>(response), WebSocketMessageType.Text, true, CancellationToken.None);
                                                  }
                                        } 
                              
                              }
                              else if (packetmessage.Message == "RecordingStream")
                              {
                                        
                                        var session = RecordService.RecordingSession.Where(x => x.MeetingId == packetmessage.RecordingId && x.IsOnComplete == false).FirstOrDefault();
                                        if (session is not null)
                                        {
                          
                                                  //var data = Convert.FromBase64String(packetmessage.Data);
                                                  //session.TestData.AddRange(data);
                                                  ReceviedData += packetmessage.RecordingData.LongLength;

                                                  session.MediaBuffer.PushChunk(packetmessage.RecordingData);
                                        }
                              }
                    }

                    public async Task HandleAsync(HttpContext context, WebSocket webSocket)
                    {
                              var buffer = new byte[1024 * 24];
                              var recordingid = context.Request.Query["recordingId"].ToString();

                              while (webSocket.State == WebSocketState.Open)
                              {
                                        using var ms = new MemoryStream();


                                        WebSocketReceiveResult result;

                                        try
                                        {
                                                  do
                                                  {

                                                            result = await webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                                                            ms.Write(buffer, 0, result.Count);
                                                  }
                                                  while (!result.EndOfMessage);
                                        }
                                        catch (System.Net.WebSockets.WebSocketException e)
                                        {
                                                  break;
                                        }


                                        if (result.MessageType == WebSocketMessageType.Close)
                                        {
                                                  if (webSocket.State != WebSocketState.Closed)
                                                  {
                                                            Console.WriteLine("Clossing websocket connection!");
                                                            await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed by server", CancellationToken.None);
                                                  }
                                                  Console.WriteLine($"User disconnected from webscoket : Recording ID : {recordingid}\n{JsonSerializer.Serialize(context.Request.Query)} ");
                                                  if (recordingid != string.Empty)
                                                  {
                                                            var session = RecordService.RecordingSession.FirstOrDefault(x => x.RecordingId == recordingid);
                                                            if (session is not null)
                                                            {
                                                            }
                                                  }

                                                  Console.WriteLine("WebSocket closed");

                                        }
                                        else if (result.MessageType == WebSocketMessageType.Binary)
                                        {
                                                  var messagedata = ms.ToArray();
                                                  var MeetingId= context.Request.Query["meetingId"];
                                                  var session = RecordService.RecordingSession.Where(x => x.MeetingId == MeetingId && x.IsOnComplete == false).FirstOrDefault();
                                                  if (session is not null)
                                                  {
                                                            //var data = Convert.FromBase64String(packetmessage.Data);
                                                            //session.TestData.AddRange(data);
                                                            AppLog.Log($"Appending recording  data for meeting  : {MeetingId}  {session!.SessionReceivedSize} bytes of data saved");
                                                           // ReceviedData += messagedata.LongLength;

                                                            session.MediaBuffer.PushChunk(messagedata);
                                                            session!.SessionReceivedSize += messagedata.LongLength;
                                                  }

                                                  //RecordService.PushBlob(messagedata, recordingid);
                                                  Console.WriteLine($"Received {messagedata.Length} bytes  of recording {MeetingId}");
                                        }
                                        else
                                        {

                                                  var message = Encoding.UTF8.GetString(ms.ToArray());
                                                  //string message = Encoding.UTF8.GetString(ms.ToArray(), 0, result.Count);

                                                  Console.WriteLine($"Received: {message}");
                                                  RecordSessionPacket data = new RecordSessionPacket { };
                                                  //Console.WriteLine(message);
                                                  try
                                                  {
                                                            data = JsonSerializer.Deserialize<RecordSessionPacket>(message);
                                                  }
                                                  catch (Exception e)
                                                  {
                                                          //  Console.WriteLine(message);
                                                            //Console.WriteLine($"Error received:  {e.Message} {e.InnerException?.Message} {e.StackTrace}");
                                                            continue;
                                                  }

                                                  await HandleRecordingStream(webSocket, data);

                                                  //var response = Encoding.UTF8.GetBytes($"Echo: {message}");
                                                  //await webSocket.SendAsync(new ArraySegment<byte>(response), WebSocketMessageType.Text, true, CancellationToken.None);
                                        }

                                        await ms.FlushAsync(CancellationToken.None);
                              }

                    }


          }

}
