using Microsoft.JSInterop;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Application.Service;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Tasks;
using TrechtoStreamSDK.Client.Services.Models;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Services;


public partial class RecordingService :  IAsyncDisposable
{
          public void SetBaseUrl(string url)
          {
                    BaseUrl = url;
          }
          public RecordingService(ILocalStorageService storageService, MeetingRoomService roomService , MeetingViewModel viewModel) 
          {
                    localStorage= storageService;
                    ViewModel = viewModel;
                    MeetService = roomService;

                    SetupMeetSessionHandlers();
          }
          
          public void DismissMeetSessionHandlers() 
          {

                    MeetService.OnMemberTrackReady  -= MeetServiceOnMemberTrackReady;
                    MeetService.OnMemberLeft  -= MeetServiceOnMemberLeft;
                    MeetService.OnMemberJoined  -= MeetServiceOnMemberJoined;
                    MeetService.OnDisconnected  -= MeetingServiceOnDisconnected;
                    MeetService.OnReconnecting -= MeetingServiceOnReconnecting;
                    MeetService.OnReconnected += MeetServiceOnReconnected;
          }
          
          public void SetupMeetSessionHandlers() 
          {
                    MeetService.OnMemberTrackReady += MeetServiceOnMemberTrackReady;
                  //  MeetService.OnMemberPresenting += MeetServiceOnMemberPresenting;
                    MeetService.OnMemberLeft += MeetServiceOnMemberLeft;
                    MeetService.OnMemberJoined += MeetServiceOnMemberJoined;
                    MeetService.OnDisconnected += MeetingServiceOnDisconnected;
                    MeetService.OnReconnected += MeetServiceOnReconnected;
                    MeetService.OnReconnecting += MeetingServiceOnReconnecting;
          }

          private async void MeetServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
          {
                    if (MemberPresenting != e.ParticipantId)
                    {
                              await PresentPeerStream(e.ParticipantId);
                              MemberPresenting = e.ParticipantId;
                    }
                 
          }

          private async void MeetServiceOnReconnected(object? sender, EventArgs e)
          {
                    Console.WriteLine();
                    if (BlazorJS is null || IS_STREAM_STARTED  == false)
                    {
                              return;
                    }
                    await SetConnected();
          }
          private async void MeetingServiceOnReconnecting(object? sender, EventArgs e)
          {
                    Console.WriteLine($"IS_STREAM_STARTED when @(MeetingServiceOnReconnecting) {IS_STREAM_STARTED}");
                    if (BlazorJS is null || IS_STREAM_STARTED == false)
                    {
                              return;
                    }
                    recordingSocket = new ClientWebSocket();
                    await SetDisconnected();
          }
          private async void MeetingServiceOnDisconnected(object? sender, EventArgs e)
          {
                    if (BlazorJS is null || IsCurrentlyRecording == false)
                    {
                              return;
                    }
                    await SetDisconnected();
          }

          private void MeetServiceOnMemberJoined(object? sender, ParticipantJoinedArgs e)
          {

          }

          private async void MeetServiceOnMemberLeft(object? sender, ParticipantLeftArgs e)
          {
                    if (BlazorJS is null ||  IsCurrentlyRecording == false)
                    {
                              return;
                    }
                    await RemovePeerStream(e.ParticipantId);
          }

          private async void MeetServiceOnMemberTrackReady(object? sender, ParticipantTrackReadyArgs e)
          {
                   // Console.WriteLine($"BlazorJS {BlazorJS is null} at recording");
                    if (BlazorJS is null || IS_STREAM_STARTED==false) 
                    {
                              Console.WriteLine("Not recording");
                              return;
                    }
                    if (e.Kind == "audio")
                    {
                              Console.WriteLine($"[REC] Setting audio track for participant {e.ParticipantId}");
                              await SetMemberAudioTrack(e.ParticipantId, e.Track);
                    }
                    else if (e.Kind == "video")
                    {
                              if (e.ParticipantId == ViewModel.MeetingParticipant.Id)
                              {
                                        Console.WriteLine($"[REC] Setting video track for participant {e.ParticipantId}");
                                        await SetMemberVideoTrack(e.ParticipantId, e.Track);
                              }
                              else if (MemberPresenting != string.Empty)
                              {
                                        Console.WriteLine($"[REC] Setting video track for participant {e.ParticipantId}");
                                        await SetMemberVideoTrack(e.ParticipantId, e.Track);
                              }
                    }
                    if (e.Kind == "video")
                    {
                              if (e.ParticipantId == RequestedMemebrStreamId)
                              {
                                        Console.WriteLine($"Presenting peer video {e.ParticipantId}");
                                        await PresentPeerStream(e.ParticipantId);
                              }
                    }
          }

          private IJSObjectReference BlazorJS { get; set; } = null!; // This is the JS object reference for the BlazorJS interop

          public double RecordingTimeinSeconds { get; set; } = 0;

          public int UploadFailCount { get; set; } = 0;

          public ListChunkBuffer BufferManager { get; set; } = new ListChunkBuffer();

          RecordingSession recordSession { get; set; } = new RecordingSession();

          public string BaseUrl { get; set; } = string.Empty;

          public bool IsCurrentlyRecording
          {
                    get {
                              return IS_STREAM_STARTED && recordingSocket.State == WebSocketState.Open && MediaRecorderService.IsRecording;
                    }
          }

          JsonSerializerOptions jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
         
          private DotNetObjectReference<RecordingService>? RecordingServiceJS { get; set; }

          public MeetingRoomService MeetService { get; set; }

          public bool IsOnReconnect { get; set; } = false;

          public bool IsMeetingDisconnected { get; set; } = false;

          public double RecordDataTimeInterval { get; set; } = 0;

          ILocalStorageService? localStorage;

          private HttpClient recordingClient = new HttpClient();

          public bool IsUploading { get; set; }

          long dataTotalSize { get; set; } = 0;

          int uploadSize { get; set; } = 0;

          bool isFirstUpload { get; set; } = true;



          bool shouldUplaod { get; set; } = true;

          public MediaRecorder MediaRecorderService { get; set; }

          public event EventHandler OnRecording;

          private bool IS_ONREC_TRIGGERED = false;

          public async Task<bool> IS_RECORDING()
          {
                   
                              if (MediaRecorderService is null || recordingSocket is null)
                              {
                                        return false;
                              }
                              var recorderState = await MediaRecorderService.GetStateAsync();
                              return (IS_RECORDING_COMEPLETE == false && recordingSocket.State == WebSocketState.Open && recorderState == "recording");
                    
          }
          



          public static bool IsLastUpload { get; set; } = false;

          int CHUNK_SIZE = 256 * 2 * 1024;//1024 * 1024;

          public bool IsOnUpload { get; set; } = false;

          public bool IsSaving { get => IsLastUpload && BufferManager.DataAvailable() > 0; }

          System.Timers.Timer? socketTimer;

          public string Uploadurl { get; set; } = string.Empty;

          public ListChunkBuffer SocketBuffer { get; set; } = new ListChunkBuffer();



          public int MaxChunk { get; set; }


          private MediaStreamMerger? RecorderStreamMerger { get; set; }

          //private NetworkStatusService networkManager { get; set; }


          public bool IsCloudRecord { get; set; } = false;

          public bool IsLocalRecord { get; set; } = false;

          public bool IsParameterized { get; set; } = false;

          private IJSRuntime? JS { get; set; }


          public MeetingViewModel ViewModel { get; set; }

          public DateTimeOffset RecordStartTime { get; set; } = DateTimeOffset.MinValue;

          public string RecordFileName { get; set; } = string.Empty;

          public string RecordingId { get; set; } = string.Empty;
          
          public bool RecordConnectionHasConnected
          {
                    get => recordConnected;
                    set
                    {
                              if (value == true && recordConnected == false)
                              {
                                        OnRecordSessionConnected?.Invoke(this, new EventArgs { });
                              }
                              else if (value == false && recordConnected == true)
                              {
                                        OnRecordSessionDisConnected?.Invoke(this, new EventArgs { });
                              }
                              recordConnected = value;
                    }
          }

          private bool recordConnected { get; set; } = false;


          public bool IsSocketConnected { get => recordingSocket.State == WebSocketState.Open; }

          public async Task InitJSModule() 
          {
                    BlazorJS=await JS.InvokeAsync<IJSObjectReference>("import", "./js/RecordingServiceJS.js");
                    if(BlazorJS is null) 
                    {
                              throw new Exception("BlazorJS has not been imported");
                    }

                   
          }

          public async Task SetDisconnected()
          {
                    var state = await MediaRecorderService.GetStateAsync();
                    Console.WriteLine($"Disconnected recording sessions since meeting on disconnect {state} {state == "recording"}.");
                    IS_ONREC_TRIGGERED = false;
                    IsMeetingDisconnected = true;
                    await ClearStreamExceptUser();
    
                    if (MediaRecorderService is not null)
                    {
                              if (state== "recording")
                              {
                                        await MediaRecorderService.PauseAsync();
                              }
                    }
                    state = await MediaRecorderService.GetStateAsync();
                    Console.WriteLine($"Recording State {state} {state == "recording"}.");
                    /*
                    return;
                    if (socketTimer is not null)
                    {
                              if (socketTimer.Enabled)
                              {
                                        socketTimer.Stop();
                              }
                              socketTimer.Dispose();
                    }*/
          }
          
          public async Task SetConnected()
          {
                    //BufferManager.ClearAll();
                    var state = await MediaRecorderService.GetStateAsync();
                    //Console.WriteLine($"Connected recording session since meeting reconnected {state}  {state == "paused"}.");
                    if (state == "paused")
                    {
                              await MediaRecorderService.ResumeAsync();
                    }
                    await ConnectWebSocket();
                    //await StartRecordingToSocket();
                    IsMeetingDisconnected = false;
                    RecordingTimeinSeconds = 0;
                    RecordDataTimeInterval = 0;
                   /* var videoTrack = MeetService.ScreenVideoTrack is not null ? MeetService.ScreenVideoTrack : MeetService.CameraVideoTrack;
                    var audioTrack = MeetService.MicAudioTrack;
                    if (videoTrack is not null || audioTrack is not null)
                    {
                              await AddUserStreams(ViewModel.MeetingParticipant.Id, audioTrack, videoTrack);
                    }*/


          }
          public double ToKBs(long bytes) 
          {
                    return Math.Round((Convert.ToDouble(bytes) / 1024.00),2);
          }
          public double ToMBs(long bytes)
          {

                    return Math.Round(Convert.ToDouble(bytes) / (1024.00*1024.00),2);
          }
          public async Task SetOnReconnect(bool reconnectflag)
          {
                    return;

                    /*  if (IsOnReconnect == true && reconnectflag==false) 
                      {
                                OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Meeting recording session resumed after reconnect." });
                      }
                      else if(IsOnReconnect==false && reconnectflag) 
                      {
                                OnRecordingInfo?.Invoke(this, new RecordingInfoEventArgs { Message = "Recording session  paused due to reconnect event. Will resume once reconnected." });
                      }
                      IsOnReconnect = reconnectflag;
                      if(MediaRecorderService is null) 
                      {
                                return;
                      }
                      if (reconnectflag)
                      {

                                        await PauseRecording();

                      }
                      else
                      {
                                if (recordingSocket.State != WebSocketState.Open || recordingSocket.State!=WebSocketState.Connecting)
                                {
                                          Console.WriteLine("Setting websocket null");
                                          recordingSocket = new ClientWebSocket() { };
                                          await StartRecordingToSocket();
                                }
                                 await PlayRecording();
                          *//*      if (Recorder.State == "paused")
                                {
                                          await RecorderResume();
                                }*//*
                      }*/
          }

          public async Task<MeetingRecordingCreateResponse> GetRecordingCredentialKeys(MeetingRecordingUrlRequest request)
          {

                    Console.WriteLine("Fecthing....");
                    var httpClient = new HttpClient();
                    var url = BaseUrl + "api/meetings/meeting-cloud-record";
                    Console.WriteLine(1);
                    var httpContent = new StringContent(JsonSerializer.Serialize(request), null, "application/json");
                    Console.WriteLine(2);
                    var response = await httpClient.PostAsync(url, httpContent);
                    Console.WriteLine(3);
                    Console.WriteLine($"Recording Is Success {response.IsSuccessStatusCode}");
                    if (response.IsSuccessStatusCode)
                    {

                              var content = await response.Content.ReadAsStringAsync();
                              Console.WriteLine(content);
                              var dataResponse = JsonSerializer.Deserialize<StreamSDKResponse>(content, jsonOptions);
                              Console.WriteLine(content);
                              if (dataResponse.Status == true)
                              {
                                        Console.WriteLine(11);
                                        var responsedata = JsonSerializer.Serialize(dataResponse.Data);
                                        var recording = JsonSerializer.Deserialize<MeetingRecordingCreateResponse>(responsedata, jsonOptions);
                                        Console.WriteLine(JsonSerializer.Serialize(recording));
                                        Console.WriteLine($"Recording Response data is {JsonSerializer.Serialize(dataResponse.Data)}");
                                        return recording;
                              }
                    }
                    return null;
          }

          public async Task PushChunk(byte[] data)
          {
           
                    if (isFirstUpload == true)
                    {
                              isFirstUpload = false;
                    }
                    BYTES_RECORDED += data.LongLength;
                    BufferManager.PushChunk(data);
          }

          private async Task InitializeStreamRecorder()
          {
                    if (IsInitialized)
                    {
                              return;
                    }
                    Console.WriteLine(222);
                    if (IsMeetingDisconnected)
                    {

                              return;
                    }
                    Console.WriteLine(333);
                    BufferManager.ClearAll();
                    Console.WriteLine(444);
                    var stream = await RecorderStreamMerger.GetResultAsync();

                    MediaRecorderService = new MediaRecorder(JS);// stream, new MediaRecorderOptions { MimeType = "video/webm" });
                                                                 // MediaRecorderService.OnChunk += MediaRecorderService_OnChunk; ;
                    await MediaRecorderService.CreateAsync(stream);

                    MediaRecorderService.OnError += (sender, e) =>
                    {
                              //BlazorJS.CallVoid("console.error", error.JSRef);
                              throw new Exception(e.ToString());
                    };

                    MediaRecorderService.OnStop += (sender, e) => { Console.WriteLine("Stopping media recorder."); OnMediaRecordingStop?.Invoke(this, new EventArgs { }); };
                    MediaRecorderService.OnDataAvailable+=async(e) =>
                    {
                              Console.WriteLine("Data available event from media recorder.");
                              await PushChunk(e);
                    };
                    await MediaRecorderService.StartAsync(1500);
                    Console.WriteLine(555);
                    IsInitialized = true;
          }

     


          public void SetRecordingId(string recordingid)
          {
                    RecordingId = recordingid;
          }

          public async Task StopCloudRecording() 
          {
                   // await StopRecorder();
                    await CompleteToSocket();
          }

          private string ParticipantId { get; set; } = string.Empty;

          public bool IS_STREAM_STARTED = false;

          

          bool IsRecordStreamSesssion { get; set; } = true;

          int recordSocketConnectionAttempt = 0;


          bool IsInitialized = false;

          bool IS_RECORDING_COMEPLETE { get; set; } = false;

          bool HAS_COMPLETED = false;

          public bool IsCompleteRecording { get; set; } = false;

          private string MemberPresenting { get; set; } = string.Empty;

          private string UserId { get; set; } = string.Empty;


          public long BYTES_RECORDED { get; set; } = 0;

          public async Task StartStreamUpload(string meetingid, string participantId)
          {
                    if (localStorage is null)
                    {
                              return;
                    }
                    var recording =  localStorage.GetItem<RecordingSession>("recording");
                    if (recording is not null)
                    {

                              if (recording.MeetingId == meetingid)
                              {
                                        recordSession = recording;
                                        recordSession.IsLoaded = true;
                                        if (recordSession.IsComplete == false && recordSession.IsStarted)
                                        {
                                                  Console.WriteLine("Seems the video upload wasnt complete");
                                                  uploadSize = Convert.ToInt32(recordSession.LastUploadLength);
                                        }
                              }


                    }
                    else
                    {
                               localStorage.SetItem<RecordingSession>("recording", recordSession);
                              Console.WriteLine("Seems the video upload was complete");
                    }
                    recordSession.MeetingId = meetingid;
                    recordSession.RecordingId = RecordingId;
                    recordingSocket = new ClientWebSocket();
                    recordSession.IsStarted = true;
                    shouldUplaod = true;
                    IsLastUpload = false;
                    Console.WriteLine("Starting upload");

                    if (socketTimer is not null)
                    {
                              if (socketTimer.Enabled)
                              {
                                        socketTimer.Stop();
                              }
                              socketTimer.Dispose();
                              socketTimer = null;
                    }

                    socketTimer = new System.Timers.Timer(2000);//1250
                    ParticipantId = participantId;

                    socketTimer.Elapsed += async (object? sender, System.Timers.ElapsedEventArgs e) =>
                    {
                              if (IsMeetingDisconnected)
                              {
                                        //Console.WriteLine("Stoppping timer since meeting on disconnect.");
                                        //socketTimer.Stop();
                              }
                           /*   if (IS_ONREC_TRIGGERED == false)
                              {
                                        if (await IS_RECORDING())
                                        {
                                                  Console.WriteLine("[REC] Invoking Onrecording event!");
                                                  OnRecording.Invoke(this, new EventArgs { });
                                                  IS_ONREC_TRIGGERED = true;
                                        }
                              }*/
                              await Task.Run(async () =>
                              {
                                        if (IS_RECORDING_COMEPLETE == false && IsMeetingDisconnected == false)
                                        {
                                                  var data = BufferManager.GetAllRemaining();

                                                  if (data.Length > 0)
                                                  {
                                                            Console.WriteLine($"[REC] Sending recording data to server {data.Length} ..");
                                                            await UploadStreamSession(meetingid, data);
                                                  }
                                        }
                              });

                              await Task.Run(async () =>
                              {

                                        //Console.WriteLine($"Websocket timer  state : {recordingSocket.State}. ");
                                        if (IsRecordStreamSesssion)
                                        {
                                                  RecordingTimeinSeconds += 2;
                                        }
                                        if (recordingSocket.State == WebSocketState.Open)
                                        {
                                                  var message = await GetWebsocketMessage();
                                                  if (message is not null)
                                                  {
                                                            if (message.Message == "RecordingStarted")
                                                            {
                                                                      Console.WriteLine("Recording session started!");
                                                                      IsRecordStreamSesssion = true;
                                                                      OnRecordSessionConnected?.Invoke(this, new EventArgs { });
                                                            }
                                                  }


                                        }
                                        else
                                        {
                                                  recordSocketConnectionAttempt++;
                                                  if (recordSocketConnectionAttempt < 20)
                                                  {
                                                            Console.WriteLine("[REC] Attemting to reconnect recording socket......");
                                                            await ConnectWebSocket();
                                                            await Task.Delay(1000);

                                                  }
                                                  else
                                                  {
                                                            Console.WriteLine("[REC] Invoking on disconnected....");
                                                            if (HAS_COMPLETED == false && IsMeetingDisconnected == false)
                                                            {
                                                                      OnRecordSessionDisConnected?.Invoke(this, new EventArgs { });
                                                            }
                                                            if (socketTimer is not null)
                                                            {
                                                                      if (socketTimer.Enabled)
                                                                      {
                                                                                socketTimer.Stop();
                                                                      }
                                                            }
                                                  }
                                        }
                              });
                    };
                    socketTimer.Start();
                    RecordStartTime = DateTimeOffset.UtcNow;
                    //await StartRecorder();
                    await StartRecordingToSocket();
                    await StartStreamSession();
          }

          

          public async Task StartRecorder()
          {
           
                    if (IsParameterized == false)
                    {
                              throw new Exception("Start Recorder not Initialized with parameters . Call SetParameters ");
                    }

                    Console.WriteLine(11);
                    if (JS is null)
                    {
                              return;
                    }

                    //await RecorderStreamMerger.AddStreamAsync(userstream);
                    //await AddPeerStream(UserId, UserStream);
                    await PresentUserStream();
                    Console.WriteLine(22);
                    var mergerstream = await RecorderStreamMerger.GetResultAsync();
                    Console.WriteLine(33);
                    if (RecordingServiceJS is null)
                    {
                              return;
                    }
                    Console.WriteLine(44);
                    await InitializeStreamRecorder();
                    Console.WriteLine(55);
                    RecordStartTime = DateTimeOffset.UtcNow;
                    ViewModel.IsRecording = true;
                    return;
          }
          public async Task StopRecorder()
          {
                    // Recorder?.Stop();
                    if (MediaRecorderService is not null)
                    {
                              await MediaRecorderService.StopAsync();
                    }
                    
                    //  Recorder?.RequestData();
                    foreach (var peer in ViewModel.MemberTracks.ToList())
                    {
                              //ParticipantStreams.Remove(peer);
                              await RemovePeerStream(peer.ParticipantId);
                    }
                    ViewModel.IsRecording= false;

          }



        
          

          public async Task DownloadWebM(string filename, byte[] data)
          {
                 await MediaRecorderService.DownloadWebm(filename, data);
          }

          

       

          public async Task StopUploading()
          {
                    ViewModel.IsRecording = false;
                    IsCompleteRecording = true;
                  
                    await CompleteToSocket();

                    OnRecordUploadComplete?.Invoke(this, new EventArgs());
                    
                    if (localStorage is not null)
                    {
                               localStorage.Clear();
                    }
                 
          }


          
       

          public async Task CloudRecord()
          {
                    IsCloudRecord = true;
                    IsLocalRecord = false;
                    //await StartRecorder(string.Empty);
          }

          public async Task SetRecordingParameters( IJSRuntime js, DotNetObjectReference<RecordingService> service, int interval = 1000)
          {

                    JS = js;
                    //Create the recorder merger and add the stream to it
                   
                    
                    RecordDataTimeInterval = interval;
              
                    IsParameterized = true;
                    RecordingServiceJS = service;
                    //networkManager = new NetworkStatusService(js,new HttpClient());
                   // await networkManager.InitializeAsync();
                   MediaRecorderService = new MediaRecorder(js);
                   
                    this.RecorderStreamMerger = new MediaStreamMerger(JS);
                    await this.RecorderStreamMerger.InitializeAsync(1920, 1080);
                    await InitJSModule();
                    // await RecorderStreamMerger.InitializeAsync();
          }

         

        
        

          async ValueTask IAsyncDisposable.DisposeAsync()
          {
                    DismissMeetSessionHandlers();
                    if (MediaRecorderService is not null)
                    {

                              await MediaRecorderService.DisposeAsync();
                    }
                    if (RecorderStreamMerger is not null)
                    {
                              await RecorderStreamMerger.DisposeAsync();
                    }
                    foreach(var stream in ParticipantStreams)
                    {
                              await stream.Value.Item1.DisposeAsync();
                              await stream.Value.Item2.DisposeAsync();
                    }
                   
                    ParticipantStreams.Clear();
    
          }
}



