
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
                    public long SessionDataSize { get; set; } = 0;
                    public long SessionReceivedSize { get; set; } = 0;
                    public string UserConnectionId { get; set; } = string.Empty;
                    public bool IsOnComplete { get; set; } = false;
                    public string RecordingId { get; set; } = string.Empty;
                    public long LastUploadLength { get; set; } = 0;
                    public string UploadPath { get; set; } = string.Empty;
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

                    //public List<RecordStreamProcessor> RecordProcesses { get; set; } = new List<RecordStreamProcessor>();

                    public List<Thread> UploadThreads = new List<Thread>();

            
                    public event EventHandler<MeetingRecordingEventArgs> OnMeetingStreamComplete;

                    // A full page exit should finalize the last server-acknowledged media,
                    // but a short SignalR reconnect must not split the recording. The timer
                    // runs asynchronously and is cancelled by KeepRecordingSessionAlive.
                    private readonly object _disconnectFinalizerSync = new();
                    private readonly Dictionary<string, CancellationTokenSource> _disconnectFinalizers = new(StringComparer.Ordinal);
                    private static readonly TimeSpan DisconnectFinalizeGracePeriod = TimeSpan.FromSeconds(60);

                    public RecordingSingleton()
                    {
                              Directory.CreateDirectory("Recordings");
                            //  FFmpeg.AutoGen.ffmpeg.RootPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg");

                              //   avdevice_register_all();
                    }

                    public async Task StartRecordingSession(string meetingid, string recordingid, string userid, string upoadurl,string connectionid="")
                    {
                              // A completed recording may still be draining through the background
                              // uploader. It must not block a newer recording for the same meeting.
                              if (!RecordingSession.Any(x => x.MeetingId == meetingid && x.IsOnComplete == false))
                              {
                                        var session = new RecordSession() { RecordingId = recordingid, UploadPath = upoadurl, RecorderActive = true, UserId = userid, MeetingId = meetingid, UserConnectionId = connectionid };
                                        RecordingSession.Add(session);
                                        Console.WriteLine($"Created recording session : {JsonSerializer.Serialize(session)}");
                              }
                              else
                              {
                                        AppLog.Log($"A recording session is already active for meeting {meetingid}; not creating duplicate recording {recordingid}.");
                              }
                    }

                    public void ScheduleFinalizeAfterDisconnect(string userId, string meetingId, TimeSpan? gracePeriod = null, string? connectionId = null)
                    {
                              // Prefer the exact recorder connection when one is known. This avoids
                              // finalizing a recording because an unrelated meeting/UI connection dropped.
                              var session = RecordingSession.FirstOrDefault(x =>
                                        x.UserId == userId && x.MeetingId == meetingId && !x.IsOnComplete &&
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

                    public void MarkRecorderConnected(string userId, string meetingId, string connectionId = "")
                    {
                              var session = RecordingSession.FirstOrDefault(x =>
                                        x.UserId == userId && x.MeetingId == meetingId && !x.ExplicitlyCompleted);
                              if (session is null) return;

                              lock (_disconnectFinalizerSync)
                              {
                                        // A disconnect timeout may win the race with SignalR's reconnect
                                        // callback. Re-open that same retained session instead of forcing
                                        // the client to create a second Mux upload.
                                        if (session.ExplicitlyCompleted) return;
                                        session.IsOnComplete = false;
                                        session.HasReceivedComplete = false;
                                        session.SessionDataSize = 0;
                                        if (_disconnectFinalizers.TryGetValue(session.RecordingId, out var pending))
                                        {
                                                  _disconnectFinalizers.Remove(session.RecordingId);
                                                  pending.Cancel();
                                                  pending.Dispose();
                                        }
                                        if (!string.IsNullOrWhiteSpace(connectionId))
                                                  session.UserConnectionId = connectionId;
                                        session.RecorderActive = true;
                              }
                              AppLog.Log($"[REC] Recorder reconnected for recording {session.RecordingId}; pending disconnect finalization cancelled.");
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
                              try
                              {
                                        await Task.Delay(gracePeriod, token);
                                        lock (_disconnectFinalizerSync)
                                        {
                                                  // Another schedule or a reconnect may have superseded this timer.
                                                  if (!_disconnectFinalizers.TryGetValue(recordingId, out var current) || !ReferenceEquals(current, owner))
                                                            return;
                                                  _disconnectFinalizers.Remove(recordingId);

                                                  var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingId);
                                                  if (session is null || session.IsOnComplete) return;
                                                  session.RecorderActive = false;
                                                  session.IsOnComplete = true;
                                                  session.HasReceivedComplete = true;
                                                  // Record the server-acknowledged size as the final known size.
                                                  // This remains accurate even when a browser refresh prevents its stop callback.
                                                  session.SessionDataSize = session.SessionReceivedSize;
                                                  AppLog.Log($"[REC] Finalizing disconnected recording {recordingId} ({session.SessionReceivedSize} acknowledged bytes); buffered media will be flushed by the background uploader.");
                                        }
                              }
                              catch (OperationCanceledException)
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

                    public static async Task<bool> UploadData(long lastupload, byte[] data, string uploadpath, bool islastupload)
                    {
                              //var contentSizeHeader = $"bytes {lastupload}-{(lastupload + data.LongLength - 1)}/{lastupload + data.LongLength}";
                              var contentSizeHeader = islastupload ? $"bytes {lastupload}-{(lastupload + data.LongLength - 1)}/{lastupload + data.LongLength}" : $"bytes {lastupload}-{(lastupload + data.Length - 1)}/*";
                              //Console.WriteLine($"data.Length : {data.Length} ,contentSizeHeader: {contentSizeHeader} {uploadpath} {islastupload}");

                              using var content = new ByteArrayContent(data, 0, data.Length);
                              content.Headers.Add("Content-Length", data.Length.ToString());
                              content.Headers.Add("Content-Range", contentSizeHeader);
                              
                              try
                              {
                                        using var response = await RecordingUploadClient.PutAsync(uploadpath, content, CancellationToken.None);
                                        if (response.IsSuccessStatusCode || (int)response.StatusCode == 308)
                                        {
                                                  Console.WriteLine($"Successfully uploaded chunk of size {data.Length} to server; uploaded range: {contentSizeHeader}");
                                                  return true;
                                        }

                                        var responseBody = await response.Content.ReadAsStringAsync();
                                        AppLog.Log($"Mux chunk upload failed with status {(int)response.StatusCode} ({response.StatusCode}); range: {contentSizeHeader}; response: {responseBody}");
                                        return false;
                              }
                              catch (Exception e)
                              {
                                        AppLog.Log($"Error uploading data chunk: {e.Message}");
                                        return false;
                              }


                    }

                    public async Task NextUpload(string recordingid)
                    {
                              var session = RecordingSession.FirstOrDefault(x => x.RecordingId == recordingid);
                              if (session is null) return;

                              // Drain a bounded batch per scheduler pass. The old implementation
                              // uploaded only one 512 KB chunk every 500 ms, imposing a low
                              // throughput ceiling even when the network and Mux were fast.
                              const int maxChunksPerPass = 8;
                              for (int i = 0; i < maxChunksPerPass; i++)
                              {
                                        if (session.MediaBuffer.DataAvailable() < ListChunkBuffer.CHUNK_SIZE)
                                                  break;

                                        var data = session.MediaBuffer.PeekNextChunk();
                                        bool isUploaded = await UploadData(session.LastUploadLength, data, session.UploadPath, false);
                                        if (!isUploaded)
                                                  break; // Keep the data buffered for retry.

                                        session.MediaBuffer.DiscardUploadedChunk(data.Length);
                                        session.LastUploadLength += data.LongLength;
                                        await WriteToFile(session.RecordingId, data);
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
                              if (session is null)
                              {
                                        return false;
                              }

                              var available = session.MediaBuffer.DataAvailable();
                              if (available == 0)
                              {
                                        return true;
                              }

                              if (available > int.MaxValue)
                              {
                                        throw new InvalidOperationException($"Recording {recordingId} has too much buffered data for a single final upload.");
                              }

                              var data = session.MediaBuffer.PeekAll();
                              bool isUploaded = await UploadData(session.LastUploadLength, data, session.UploadPath, true);
                              if (!isUploaded)
                              {
                                        return false;
                              }

                              session.MediaBuffer.DiscardUploadedChunk(data.Length);
                              session.LastUploadLength += data.LongLength;
                              await WriteToFile(session.RecordingId, data);
                              return true;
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
                              if (session is not null)
                              {
                                        var data = session.MediaBuffer.GetAllRemaining();
                                        //  Console.WriteLine("Uploading data of chunk size");
                                        if (data.Length > 0)
                                        {
                                                  //await AppendBlobSession(recordingId, data);
                                                  //  return;
                                                  bool isUploaded = await UploadData(session.LastUploadLength, data, session.UploadPath, false);
                                                  if (isUploaded)
                                                  {
                                                            session.LastUploadLength += data.LongLength;
                                                  }

                                        }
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

                    public RecordingBackgroundService(RecordingSingleton service, IMeetingsRepository meetingrepo, IConfiguration configuration, IHubConnectionService hubConnService, ILogger<RecordingBackgroundService> logger)
                    {
                              RecordingSessService = service;
                              MeetingsRepository = meetingrepo;
                              Configuration = configuration;
                              HubConnService = hubConnService;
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
                              RecordingSessService.OnMeetingStreamComplete += RecordingSessServiceOnMeetingStreamComplete;
                              try
                              {
                                        while (!stoppingToken.IsCancellationRequested)
                                        {
                                                  foreach (var session in RecordingSessService.RecordingSession.ToArray())
                                                  {
                                                            try
                                                            {
                                                                      if (session.IsOnComplete)
                                                                      {
                                                                                if (session.MediaBuffer.DataAvailable() >= ListChunkBuffer.CHUNK_SIZE)
                                                                                {
                                                                                          await RecordingSessService.NextUpload(session.RecordingId);
                                                                                          continue;
                                                                                }

                                                                                bool uploaded = await RecordingSessService.CompleteUpload(session.RecordingId);
                                                                                if (!uploaded)
                                                                                {
                                                                                          _logger.LogWarning("Final recording upload failed for recording {RecordingId}; buffered data will be retried.", session.RecordingId);
                                                                                          continue;
                                                                                }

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
                    IConfiguration Configuration { get; set; }

                    private RecordingSingleton RecordService { get; set; }

                    
                    public ListChunkBuffer BufferManager { get; set; } = new ListChunkBuffer();

                    IMeetingsRepository MeetingsRepository { get; set; }
                    //  List<byte> TestData { get; set; } = new List<byte>(); 
                    private long CHUNKSIZE = 1024 * 256 * 2;

                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="hubConnectionService"></param>
                    /// <param name="logger"></param>
                    public RecordingSessionService(RecordingSingleton recordService, IMeetingsRepository meetingsRepository, IConfiguration configuration)
                    {
                              RecordService = recordService;
                              MeetingsRepository = meetingsRepository;
                              Configuration = configuration;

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
                                                  passthrough = meetingTitle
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
                              Console.WriteLine($"Response url: {responseContent} ");
                              return responseObject;
                    }
                    
                    public long ReceviedData = 0;
                    
                    public async Task HandleRecordingStream(WebSocket websocket, RecordSessionPacket packetmessage)
                    {
                              if (packetmessage.Message == "StartRecordingStream")
                              {
                                        var request = JsonSerializer.Deserialize<MeetingRecordingStartRequest>(packetmessage.Data);
                                        AppLog.Log($"Checking if User id {packetmessage.UserId} {JsonSerializer.Serialize(packetmessage)} has recordings of meeting id  {packetmessage!.MeetingId}   \n  recording user ids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.UserId).ToList())} \n recording meeting ids {JsonSerializer.Serialize(RecordService.RecordingSession.Select(x => x.MeetingId).ToList())} ");
                                        var session = RecordService.RecordingSession.FirstOrDefault(x => x.UserId == packetmessage.UserId && packetmessage!.MeetingId == x.MeetingId);
                                        if (session is not null)
                                        {
                                                  AppLog.Log("Setting meeting recording on complete");
                                                  session.IsOnComplete = true;
                                        }
                                        var recordid = Guid.NewGuid().ToString();
                                        var meeting = await MeetingsRepository.GetMeeting(request.MeetingId);
                                        var uploadresponse = await CreateRecordingUpload(recordid, meeting.Title);
                                        var recording = new MeetingRecordingEntity { Id = recordid, MeetingId = request.MeetingId, PassCode = meeting.PassCode, StartTime = DateTime.UtcNow, RecordingParticipantId = request.ParticipantId, Title = meeting.Title, State = RecordingStatus.ONGOING, VideoUrl = uploadresponse.Data.Url, UploadId = uploadresponse.Data.Id };
                                        AppLog.Log($"recording : {JsonSerializer.Serialize(recording)}");
                                        await MeetingsRepository.AddMeetingRecording(recording);
                                        await RecordService.StartRecordingSession(request.MeetingId, recordid, request.UserId, uploadresponse.Data.Url);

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

                                                  session.IsOnComplete = true;
                                                  session.HasReceivedComplete = true;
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
