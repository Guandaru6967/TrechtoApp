/*using Microsoft.JSInterop;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TrechtoStreamSDK.Client.Services.EventArguments;
using TrechtoStreamSDK.Client.Services.Models;

namespace TrechtoStreamSDK.Client.Services
{
    public partial class RecordingService : IAsyncDisposable
    {
        // Fields (moved from original)
        private readonly IJSRuntime JsRuntime;
        private IJSObjectReference? Module;
        private DotNetObjectReference<RecordingService>? DotNetRef;
        private ClientWebSocket? RecordingSocket;
        private System.Timers.Timer? SocketTimer;
        private readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private bool IsRecordingComplete = false;
        private bool HasCompleted = false;
        private bool IsMeetingDisconnected = false;
        private bool IsOnReconnect = false;
        private bool IsStreamStarted = false;
        private int RecordSocketConnectionAttempt = 0;
        private long RecordingTimeSeconds = 0;
        private readonly ListChunkBuffer BufferManager = new();
        private RecordingSession RecordSession = new();
        private string UserId = string.Empty;
        private string ParticipantId = string.Empty;
        private string BaseUrl = string.Empty;
        private bool IsParameterized = false;
        private bool IsCloudRecord = false;
        private bool IsLocalRecord = false;
        private bool IsInitialized = false;
        private int RecordDataTimeInterval = 1000;
        private MediaStreamMerger? StreamMerger;
        private IJSObjectReference? MergedStream;
        private bool HasPlayed = false; // for disconnect/reconnect voice

        // Public Properties
        public double RecordingTimeInSeconds { get; set; }
        public int UploadFailCount { get; set; }
        public ListChunkBuffer BufferManagerInstance => BufferManager;
        public string ApiBaseUrl { get => BaseUrl; set => BaseUrl = value; }
        public bool MeetingDisconnected { get => IsMeetingDisconnected; set => IsMeetingDisconnected = value; }
        public bool ReconnectFlag { get => IsOnReconnect; set => IsOnReconnect = value; }
        public bool CloudRecording { get => IsCloudRecord; set => IsCloudRecord = value; }
        public bool LocalRecording { get => IsLocalRecord; set => IsLocalRecord = value; }
        public bool ParametersSet => IsParameterized;
        public string CurrentRecordingId { get; set; } = string.Empty;
        public string RecordingFileName { get; set; } = string.Empty;
        public bool IsCurrentlyRecording => !IsRecordingComplete && RecordingSocket?.State == WebSocketState.Open;
               
        public RecordingService(IJSRuntime jsRuntime)
        {
            JsRuntime = jsRuntime;
            StreamMerger = new MediaStreamMerger(jsRuntime);
        }

        // The rest of the methods/properties are preserved in the project but commented out below

        *//*
        public async Task InitializeAsync(string baseUrl)
        {
            BaseUrl = baseUrl;
            Module = await JsRuntime.InvokeAsync<IJSObjectReference>("import", "./RecordingServiceJS.js");
            DotNetRef = DotNetObjectReference.Create(this);
            await Module.InvokeVoidAsync("initialize", DotNetRef);
        }

        public async Task SetParameters(string userId, string participantId, int intervalMs = 1000)
        {
            UserId = userId;
            ParticipantId = participantId;
            RecordDataTimeInterval = intervalMs;
            IsParameterized = true;
            await StreamMerger!.InitializeAsync(1920, 1080);
            IsInitialized = true;
        }

        public async Task SetDisconnected()
        {
            IsRecordingComplete = false; // or whatever flag you used
            IsMeetingDisconnected = true;
            await ClearStreamExceptUser();
            if (Module != null)
            {
                var state = await Module.InvokeAsync<string>("getMediaRecorderState");
                if (state == "recording")
                    await Module.InvokeVoidAsync("pauseMediaRecorder");
            }
            if (SocketTimer != null && SocketTimer.Enabled)
            {
                SocketTimer.Stop();
                SocketTimer.Dispose();
                SocketTimer = null;
            }
            OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Recording paused due to disconnect." });
        }

        public async Task SetConnected()
        {
            BufferManager.ClearAll();
            if (Module != null)
            {
                var state = await Module.InvokeAsync<string>("getMediaRecorderState");
                if (state == "paused")
                    await Module.InvokeVoidAsync("resumeMediaRecorder");
            }
            IsMeetingDisconnected = false;
            RecordingTimeInSeconds = 0;
            OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Recording resumed after reconnect." });
        }

        public async Task SetOnReconnect(bool reconnectFlag)
        {
            // Simplified version of your original logic
            if (reconnectFlag)
            {
                if (!IsOnReconnect)
                    OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Recording session paused due to reconnect event. Will resume once reconnected." });
                IsOnReconnect = true;
                if (Module != null)
                    await Module.InvokeVoidAsync("pauseMediaRecorder");
            }
            else
            {
                if (IsOnReconnect)
                    OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Meeting recording session resumed after reconnect." });
                IsOnReconnect = false;
                if (RecordingSocket?.State != WebSocketState.Open)
                {
                    await ConnectWebSocket();
                    await StartStreamSession();
                }
                if (Module != null)
                    await Module.InvokeVoidAsync("resumeMediaRecorder");
            }
        }

        public async Task NotifyDisconnect()
        {
            if (!HasPlayed && Module != null)
            {
                await Module.InvokeVoidAsync("playDisconnectVoice");
                HasPlayed = true;
            }
        }

        public async Task ReconnectedToInternet()
        {
            if (HasPlayed && Module != null)
            {
                await Module.InvokeVoidAsync("playConnectedVoice");
                HasPlayed = false;
            }
        }

        private async Task ClearStreamExceptUser()
        {
            if (Module != null)
            {
                var allPeerIds = await Module.InvokeAsync<string[]>("getAllPeerIds");
                foreach (var peerId in allPeerIds.Where(id => id != UserId))
                {
                    await RemovePeerStream(peerId);
                }
            }
        }

        public async Task AddPeerStream(string peerId, IJSObjectReference mediaStream)
        {
            await StreamMerger!.AddStreamAsync(mediaStream);
            await Module!.InvokeVoidAsync("registerPeerStream", peerId, mediaStream);
        }

        public async Task RemovePeerStream(string peerId)
        {
            var streamRef = await Module!.InvokeAsync<IJSObjectReference>("getPeerStream", peerId);
            if (streamRef != null)
            {
                await StreamMerger!.RemoveStreamAsync(streamRef);
                await Module.InvokeVoidAsync("unregisterPeerStream", peerId);
            }
        }

        public async Task PresentUserStream()
        {
            await Module!.InvokeVoidAsync("setActivePresenter", UserId);
        }

        public async Task PresentPeerStream(string peerId, int width = 0, int height = 0)
        {
            if (width > 0 && height > 0)
                await StreamMerger!.SetOutputSizeAsync(width, height);
            await Module!.InvokeVoidAsync("setActivePresenter", peerId);
        }

        public async Task StartRecorder()
        {
            if (!IsParameterized) throw new Exception("Call SetParameters first.");
            if (!IsInitialized) await InitializeAsync(BaseUrl);

            MergedStream = await StreamMerger!.GetResultAsync();
            if (MergedStream == null) throw new Exception("Failed to get merged stream");

            await Module!.InvokeVoidAsync("startMediaRecorder", MergedStream, RecordDataTimeInterval);
            OnRecording?.Invoke(this, EventArgs.Empty);
        }

        public async Task StopRecorder()
        {
            await Module!.InvokeVoidAsync("stopMediaRecorder");
            OnMediaRecordingStop?.Invoke(this, EventArgs.Empty);
        }

        public async Task StartStreamUpload(string meetingId, string participantId)
        {
            ParticipantId = participantId;
            RecordSession.MeetingId = meetingId;
            RecordSession.RecordingId = CurrentRecordingId;
            RecordSession.IsStarted = true;

            var existing = await GetStoredSessionAsync();
            if (existing != null)
                RecordSession = existing;
            else
                await StoreSessionAsync(RecordSession);

            await ConnectWebSocket();
            await StartStreamSession();

            SocketTimer = new System.Timers.Timer(2000);
            SocketTimer.Elapsed += async (s, e) => await OnTimerElapsed(meetingId);
            SocketTimer.Start();
        }

        private async Task OnTimerElapsed(string meetingId)
        {
            if (IsMeetingDisconnected) { SocketTimer?.Stop(); return; }

            if (!IsRecordingComplete && !IsMeetingDisconnected)
            {
                var data = BufferManager.GetAllRemaining();
                if (data.Length > 0)
                    await UploadStreamSession(meetingId, data);
            }

            if (RecordingSocket?.State == WebSocketState.Open)
            {
                var message = await ReceiveWebSocketMessage();
                if (message?.Message == "RecordingStarted")
                    OnRecordSessionConnected?.Invoke(this, EventArgs.Empty);
            }
            else if (RecordingSocket?.State != WebSocketState.Open && RecordSocketConnectionAttempt++ < 5)
            {
                await ConnectWebSocket();
                await Task.Delay(1000);
            }
            else if (RecordSocketConnectionAttempt >= 5 && !HasCompleted && !IsMeetingDisconnected)
            {
                OnRecordSessionDisConnected?.Invoke(this, EventArgs.Empty);
                SocketTimer?.Stop();
            }

            RecordingTimeInSeconds += 2;
        }

        public async Task PushChunk(byte[] data)
        {
            BufferManager.PushChunk(data);
        }

        public async Task CompleteStreamSession()
        {
            IsRecordingComplete = true;
            await StopRecorder();
            await UploadStreamSession(RecordSession.MeetingId, BufferManager.GetAllRemaining());
            await SendWebSocketMessage(new RecordSessionPacket
            {
                Message = "CompleteRecordingStream",
                Data = RecordSession.MeetingId,
                RecordingId = RecordSession.RecordingId,
                UserId = UserId
            });
            await RecordingSocket!.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
            SocketTimer?.Stop();
            HasCompleted = true;
            OnRecordUploadComplete?.Invoke(this, EventArgs.Empty);
            await ClearLocalStorage();
        }

        private async Task ConnectWebSocket()
        {
            var wsUrl = BaseUrl.Replace("https", "wss").Replace("http", "ws") + "ws";
            RecordingSocket = new ClientWebSocket();
            await RecordingSocket.ConnectAsync(new Uri($"{wsUrl}?userId={UserId}&recordingId={RecordSession.RecordingId}"), CancellationToken.None);
        }

        private async Task StartStreamSession()
        {
            if (IsStreamStarted) return;
            var request = new MeetingRecordingStartRequest
            {
                MeetingId = RecordSession.MeetingId,
                ParticipantId = ParticipantId,
                RecordingId = RecordSession.RecordingId,
                UserId = UserId
            };
            var packet = new RecordSessionPacket
            {
                Message = "StartRecordingStream",
                Data = JsonSerializer.Serialize(request)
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

        private async Task<RecordingSession?> GetStoredSessionAsync()
        {
            return await Module!.InvokeAsync<RecordingSession?>("getStoredSession");
        }

        private async Task StoreSessionAsync(RecordingSession session)
        {
            await Module!.InvokeVoidAsync("storeSession", session);
        }

        private async Task ClearLocalStorage()
        {
            await Module!.InvokeVoidAsync("clearSession");
        }
        *//*

        public async ValueTask DisposeAsync()
        {
            SocketTimer?.Dispose();
            RecordingSocket?.Dispose();
            if (StreamMerger != null)
                await StreamMerger.DisposeAsync();
            if (Module != null)
            {
                await Module.InvokeVoidAsync("dispose");
                await Module.DisposeAsync();
            }
            DotNetRef?.Dispose();
        }
    }
}
*/