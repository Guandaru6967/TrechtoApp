using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Domain.Entities;
using System.Buffers.Text;
using System.Text.Json;
using System.Threading.Tasks;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.Services.EventArguments;

namespace TrechtoStreamSDK.Client.Components
{
          public class JoinResult
          {
                    public bool Success { get; set; } = false;
                    public string Status { get; set; } = string.Empty; // "waiting" or "admitted"
                    public string MeetingId { get; set; } = string.Empty;
                    public string Error { get; set; } = string.Empty;
          }
          public record MeetingSession
          {
                    public string MeetingId { get; set; } = string.Empty;
                    public string SecureCode { get; set; } = string.Empty;
          }

          public class RoomComponentViewModel 
          {

          }

          public partial class RoomComponent
          {
                    bool hasFullScreen { get; set; } = false;

                    bool ChatActive { get; set; } = false;
                    
                    IJSObjectReference? JSModule { get; set; }

                    [Parameter]
                    public string Username { get; set; } = string.Empty;

                    [Inject]
                    public MeetingRecordingSessionService? RecordService { get; set; }

                    [Inject]
                    IJSRuntime? JS { get; set; }

                    public string TextMessage { get; set; } = string.Empty;

                    public async Task ToggleAudio()
                    {
                          /*    if(MeetingService.MicAudioTrack is null)
                              {
                                        await MeetingService.OpenMic();
                              }*/

                              AppLog.Log($"Audio objects A : MicAudioTrack {JsonSerializer.Serialize(MeetingService.MicAudioTrack)}  {JsonSerializer.Serialize(MeetingService.CameraStream)}");
                              //await 
                              if (ViewModel.MeetingParticipant.Mic) 
                              {
                                    /*    if (await MeetingService.HasAudioProducer())
                                        {*/
                                                  await MeetingService.PauseAudioProducers();
                                   //     }
                              }
                              else
                              {
                                       /* if (await MeetingService.HasAudioProducer())
                                        {*/
                                                  await MeetingService.ResumeAudioProducers();
                                      //  }
                              }
                              ViewModel.MeetingParticipant.Mic =!ViewModel.MeetingParticipant.Mic;
                              var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);
                              if(MeetingService.MicAudioTrack is null) 
                              {
                                        await MeetingService.OpenMic();
                              }
                              if(MeetingService.MicAudioTrack is null && MeetingService.CameraStream is null) 
                              {
                                       
                                        if(await MeetingService.HasAudioProducer())
                                        {
                                                  if (MeetingService.MicAudioTrack is not null)
                                                  {
                                                            await MeetingService.ProduceAudioTrack(MeetingService.MicAudioTrack);
                                                  }
                                        }
                                        else 
                                        {
                                                  await MeetingService.ProduceAudioTrack(MeetingService.MicAudioTrack);
                                        }
                              }
                              if (participant is not null)
                              {
                                        participant.IsAudioEnabled = ViewModel.MeetingParticipant.Mic;
                              }
                              var member = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                              if (member is not null)
                              {
                                        member.Mic = ViewModel.MeetingParticipant.Mic;
                              }
                             
                              AppLog.Log($"Audio objects   B : MicAudioTrack {JsonSerializer.Serialize(MeetingService.MicAudioTrack)}  {JsonSerializer.Serialize(MeetingService.CameraStream)} {await MeetingService.HasAudioProducer()}");
                             /*
                              * If the Audio producer does not exists create one and produce the audio
                              */
                              if(ViewModel.MeetingParticipant.Mic) 
                              {
                                        if (await MeetingService.HasAudioProducer() == false)
                                        {
                                                  if (MeetingService.MicAudioTrack is not null)
                                                  {
                                                            await MeetingService.ProduceAudioTrack(MeetingService.MicAudioTrack);
                                                  }
                                        }

                              }
                              //if the mic track is null device not supporting 
                              await MeetingService.ToggleAudioTracks(ViewModel.MeetingParticipant.Mic);

                              //OnStreamToggle?.Invoke(this, new EventArgs());
                              await MeetingService.InvokeToggleMemberStream();
                          
                              await InvokeAsync(StateHasChanged);
                    }

                    public async Task ToggleVideo()
                    {
                              if (await MeetingService.HasVideoProducer())
                              {
                                      /*  if (ViewModel.MeetingParticipant.Camera)
                                        {
                                                  await MeetingService.PauseVideoProducers();
                                        }
                                        else
                                        {
                                                  await MeetingService.ResumeVideoProducers();
                                        }*/
                              }
                              else
                              {
                                        if (ViewModel.MeetingParticipant.Camera)
                                        {
                                        }
                              }


                              var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);

                              ViewModel.MeetingParticipant.Camera = !ViewModel.MeetingParticipant.Camera;

                              var member = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                              if (member is not null)
                              {
                                        member.Camera = ViewModel.MeetingParticipant.Camera;

                              }
                              if (participant is not null)
                              {
                                        participant.IsVideoEnabled = ViewModel.MeetingParticipant.Camera;
                              }
                              if (MeetingService.CameraVideoTrack is null)
                              {
                                        await MeetingService.OpenCamera();
                              }
                                        await MeetingService.ToggleCameraTrack(ViewModel.MeetingParticipant.Camera);
                              
                                        await MeetingService.InvokeToggleMemberStream();
                              StateHasChanged();
                    }

                    bool IsGridMode { get; set; } = true;

                    public bool IsRecordingModalVisible { get; set; } = false;

                    public async Task StartCloudRecording() 
                    {
                              
                              await CloudRecord();
                    }

                    public async Task StopCloudRecording() 
                    {
                              await RecordService.StopRecordingSession();
                             
                    }

                    public async Task ToggleRecordingModal() 
                    {
                              IsRecordingModalVisible = !IsRecordingModalVisible;
                              await InvokeAsync(StateHasChanged);
                    }

                    [Parameter]
                    public EventCallback<string> NotifyFunction { get; set; }

                    [Inject]
                    NavigationManager NavManager { get; set; }

                    public async Task LoadPage()
                    {

                    }                    

                    public async Task ToggleView(string participantid) 
                    {
                              if (participantid is not null)
                              {
                                        SelectedParticipant = ViewModel!.Participants!.FirstOrDefault(x => x.ParticipantId == participantid);
                                        await SetSpotlightMode();
                              }
                    }

                    public async Task ToggleView()
                    {
                              if (IsGridMode)
                              {
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();     
                              }
                              IsGridMode = !IsGridMode;
                              await InvokeAsync(StateHasChanged);
                    }

                    public async Task SetSpotlightMode() 
                    {
                              if (SelectedParticipant == null) 
                              {
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                              }
                              IsGridMode = false;
                              await InvokeAsync(StateHasChanged);
                    }

                    public async Task SetGridMode() 
                    {
                              IsGridMode = true;
                              StateHasChanged();
                    }
                    
                    public ParticipantModel? SelectedParticipant { get; set; } = new ParticipantModel();

                    public MeetingParticipantEntity? SelectedMember => ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == SelectedParticipant.ParticipantId);
                    
                    ChatComponent? MeetingChatComponent { get; set; }

                    public async Task ToggleChat()
                    {
                              if (MeetingChatComponent is not null)
                              {
                                        //ChatActive = !ChatActive;
                              
                                        await MeetingChatComponent.ToggleChat(); 
                              }
                    }

                    protected override async Task OnInitializedAsync()
                    {
                              await base.OnInitializedAsync();
                              MeetingService.OnMemberTrackReady += OnMemberTrackReady;

                              MeetingService.OnMemberJoined += OnMemberJoined;
                              MeetingService.OnMemberLeft += OnMemberLeft;
                              MeetingService.OnScreenStreamReady += OnScreenStreamReady;

                              MeetingService.OnMeetingLoaded += OnMeetingLoaded;

                              MeetingService.OnMemberStreamToggle += OnMemberStreamToggle;
                              MeetingService.OnMemberPresenting += MeetingServiceOnMemberPresenting;

                              MeetingService.OnChatMessage += OnChatMessage;

                     
                             // RecordService.OnRecordingError += RecordServiceOnRecordingError;
                              RecordService!.OnRecording += OnRecordRTCConnected;

                              MeetingService.OnDisconnected += MeetingServiceOnDisconnect;
                              MeetingService.OnReconnecting += MeetingServiceOnReconnecting;
                              MeetingService.OnReconnected += MeetingServiceOnReconnected;
                            
                              //Test();
                    }

                    public enum ConnectionState 
                    {
                              Reconnecting,
                              Reconnected,
                              Disconnected,
                              Connected
                    }

                    public Tuple<string,string> ConnectionMessage
                    {
                              get 
                              {
                                        if(MeetingConnectionState == ConnectionState.Reconnecting) 
                                        {
                                                  return new ("Rejoining meeting ", "Disconnected from meeting. Attempting to reconnect to the meeting.");
                                        }
                                        else if(MeetingConnectionState == ConnectionState.Disconnected)
                                        {
                                                  return new ("Disconnected from meeting.","Failed to reconnect to meeting.You have been disconnected from the meeting.");
                                        }
                                        else
                                        {
                                                  return new ("Connected .","Successfully connected to meeting");
                                        }
                              }
                    }

                    public ConnectionState MeetingConnectionState { get; set; }=ConnectionState.Connected;

                    private void MeetingServiceOnReconnecting(object? sender, EventArgs e)
                    {
                              MeetingConnectionState=ConnectionState.Reconnecting;
                              StateHasChanged();
                    }

                    private async void MeetingServiceOnReconnected(object? sender, EventArgs e)
                    {
                             MeetingConnectionState=ConnectionState.Connected;
                              await InvokeAsync(StateHasChanged);
                    }

                    private async void MeetingServiceOnDisconnect(object sender, EventArgs e)
                    {
                          
                              MeetingConnectionState = ConnectionState.Disconnected;
                              StateHasChanged();
                              AppLog.Log("Disconenctd from meeting...");
                    }

                    private async void OnRecordRTCConnected(object sender, EventArgs e)
                    {
                              //await RecordingModule.InvokeVoidAsync("PlayAnimation");
                              ViewModel.IsRecording = true;
                    }

                    public async void OnChatMessage(object sender, EventArgs e) 
                    {
                              await InvokeAsync(StateHasChanged);
                    }
                    
                    private async Task OnPresent(string participantid) 
                    {
                              AppLog.Log($"Presenting user of id {participantid}");
                              if(SelectedParticipant is null) 
                              {
                                        var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == participantid);
                                        participant!.Screen = true;
                                        await ToggleView(participantid);
                                        MemberPresenting = participantid;
                                        await RecordService!.PresentPeerStream(participantid);
                                        return;
                              }
                              if (participantid != SelectedParticipant!.ParticipantId)
                              {
                                        var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == participantid);
                                        participant!.Screen = true;
                                        await ToggleView(participantid);
                                        MemberPresenting = participantid;
                                      
                                                  await RecordService!.PresentPeerStream(participantid);
                                        
                              }
                    }
                   
                    private async void MeetingServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {
                              bool PresentationSucc = false;
                              if (e.ToggleAction)
                              {
                                        try
                                        {
                                                  AppLog.Log(131);
                                                  await OnPresent(e.ParticipantId);
                                                  PresentationSucc = true;
                                              /*    */
                                                  AppLog.Log(132);
                                        }
                                        catch 
                                        {

                                        }
                                        if (await MeetingService.HasMemberVideoElement(e.ParticipantId) ==false) 
                                        {
                                                  AppLog.Log("Member presenting has not been loaded! ");
                                                  new System.Threading.Timer(async _ =>
                                                  {
                                                            AppLog.Log("Executing spotlightmode since failed presenting first time. ");
                                                            await SetSpotlightMode();
                                                  }, null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
                                        }
                                        else 
                                        {
                                                  AppLog.Log("Member presenting has  been loaded !");
                                        }
                              }
                              else 
                              {
                                        IsGridMode = true;
                                        MemberPresenting= string.Empty;
                                        var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == e.ParticipantId);
                                        participant!.Screen = false;
                                        await InvokeAsync(StateHasChanged);
                              }
                    }
                    
                    public async Task RefreshMeeting() 
                    {
                              await MeetingService.RefreshMeetingPage();
                    }

                    public async Task ToggleScreenShare() 
                    {
                              AppLog.Log($"Sharing video HasVideoProducer : {await MeetingService.HasVideoProducer()}");
                              if (ViewModel.MeetingParticipant.Screen ==false)
                              {
                                        //await MeetingService.DisableCamera();
                                        /*if (ViewModel.MeetingParticipant.Camera == false) 
                                        {
                                                  ViewModel.MeetingParticipant.Camera = true;
                                                  await MeetingService.InvokeToggleMemberStream();
                                        }*/
                                  
                                                  ViewModel.MeetingParticipant.Screen = true;
                                                  ViewModel.MeetingParticipant.Camera = false;
                                                  await MeetingService.SwapTracks("screen");
                                                  await MeetingService.ResumeVideoProducers();
                                   

                              }
                              else 
                              {
                                        await MeetingService.InvokeMemberPresenting(false);
                                        await MeetingService.PauseVideoProducers();

                                        await MeetingService.CloseScreenVideoTrack();
                                        //ViewModel.MeetingParticipant.Camera = false;
                                    
                                        //await MeetingService.InvokeToggleMemberStream();

                                      if(MeetingService.CameraVideoTrack is not null) 
                                            {
                                                  if (ViewModel.MeetingParticipant.Camera) 
                                                  {
                                                       //     await MeetingService.SwapTracks("camera");

                                                  }
                                                     //
                                            }
                              }
                    }

                    public async Task LeaveMeeting()
                    {
                              MeetingService.IsLeavingMeeting = true;
                              if (RecordService!.SHOULD_RECORD)
                              {

                                        try
                                        {
                                                  await RecordService.StopRecordingSession();
                                                  return;
                                        }
                                        catch
                                        {
                                                  AppLog.Log("Error stopping recording session");
                                        }
                              }
                              await MeetingService.LeaveMeeting();


                    }
                    
                    private void MeetingService_OnMemberTrackReady(object? sender, ParticipantTrackReadyArgs e)
                    {
                              //throw new NotImplementedException();
                            
                              StateHasChanged();
                    }

                    public string MemberPresenting { get; set; } = string.Empty;

                    private async void  OnMemberStreamToggle(object? sender, EventArgs e)
                    {
                              //StateHasChanged();//   throw new NotImplementedException();

                              await InvokeAsync(StateHasChanged);
                    }

                    private void OnMeetingLoaded(object? sender, EventArgs e)
                    {
                              StateHasChanged();
                    }

                    private async void OnMemberTrackReady(object? sender, Services.ParticipantTrackReadyArgs e)
                    {
                              StateHasChanged();
                              //RecordService.AddUserStreams(e.ParticipantId, e.Track,e);
                   
                    }

                    private void OnMemberLeft(object? sender, EventArgs e)
                    {
                              if (ViewModel.JoinedParticipants.Where(x => x.Id == MemberPresenting).Any() == false && IsGridMode==false) 
                              {

                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                                        
                              }
                              StateHasChanged();
                    }

                    private void OnMemberJoined(object? sender, EventArgs e)
                    {
                              StateHasChanged();
                    }

                    public async Task EnsurePresentation() 
                    {
                              if (ViewModel.JoinedParticipants.Any(x=>x.Screen) && IsGridMode)
                              {
                                        var presenter = ViewModel.JoinedParticipants.FirstOrDefault(x=>x.Screen);
                                        if(presenter!.Id!=SelectedParticipant!.ParticipantId || IsGridMode)
                                        {
                                                  await OnPresent(presenter.Id);
                                        }
                              }
                              
                    }

                    private void OnScreenStreamReady(object? sender, Services.ParticipantStreamArgs e)
                    {
                              
                    }

                    private void Test() 
                    {

                              ViewModel.Participants = new List<ParticipantModel>
{
    new ParticipantModel
    {
        ParticipantId = "user_1",
        IsVideoEnabled = true,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_2",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_3",
        IsVideoEnabled = true,
        IsAudioEnabled = false,
        Connected = false,
        Connecting = true,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_4",
        IsVideoEnabled = false,
        IsAudioEnabled = false,
        Connected = false,
        Connecting = true,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_5",
        IsVideoEnabled = true,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },   new ParticipantModel
    {
        ParticipantId = "user_33",
        IsVideoEnabled = true,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },   new ParticipantModel
    {
        ParticipantId = "user_44",
        IsVideoEnabled = true,
        IsAudioEnabled = false,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },   new ParticipantModel
    {
        ParticipantId = "user_56",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
     new ParticipantModel
    {
        ParticipantId = "user_21",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_22",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_23",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_24",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_25",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_26",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_27",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_28",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_29",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    },
    new ParticipantModel
    {
        ParticipantId = "user_30",
        IsVideoEnabled = false,
        IsAudioEnabled = true,
        Connected = true,
        Connecting = false,
        ProducerTracks = new ParticipantProducerTracks()
    }
};//.Take(2).ToList();
                              ViewModel.JoinedParticipants = ViewModel.Participants.Select(x =>
                              new MeetingParticipantEntity
                              {
                                        Camera = x.IsVideoEnabled,
                                        Mic = x.IsAudioEnabled,
                                        Id = x.ParticipantId,
                                        UserName = "USR-"+Guid.NewGuid().ToString().Replace("-","").Substring(0,4)

                              }).ToList() ;
                              ViewModel.MeetingParticipant = ViewModel.JoinedParticipants.FirstOrDefault();
                              MeetingService.ChatMessages = new List<ChatMessageEntity>
{
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "Hey everyone, can you hear me?",
        SenderName = "Alex",
        SenderId = "user_1",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-15)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "Yes, loud and clear 👍",
        SenderName = "Brian",
        SenderId =ViewModel.MeetingParticipant.Id,
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-14)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = true,
        Message = "<b>Welcome</b> to the meeting!",
        SenderName = "Host",
        SenderId = "host_1",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-13)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "Can someone share the design link?",
        SenderName = "Clara",
        SenderId = "user_3",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-12)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = true,
        Message = "<a href='https://figma.com'>Here it is</a>",
        SenderName = "David",
        SenderId = "user_4",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-11)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "Thanks, opening it now.",
        SenderName = "Clara",
        SenderId = "user_3",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-10)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "We should focus on the mobile layout first.",
        SenderName = "Ethan",
        SenderId = "user_5",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-8)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = true,
        Message = "<i>Agreed</i>, mobile is priority.",
        SenderName = "Fiona",
        SenderId = "user_6",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-7)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "I'll handle the backend endpoints.",
        SenderName = "George",
        SenderId = "user_7",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-5)
    },
    new ChatMessageEntity
    {
        Id = Guid.NewGuid().ToString(),
        ChatRoomId = "room_1",
        IsHtmlMessage = false,
        Message = "Perfect, let's sync again tomorrow.",
        SenderName = "Host",
        SenderId = "host_1",
        TimeStamp = DateTimeOffset.UtcNow.AddMinutes(-2)
    }
};
                              SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                    }
                    
                    public string GridCount() 
                    {
                              if (ViewModel.Participants.Count >= 10) 
                              {
                                        return "4";
                              }
                              if (ViewModel.Participants.Count > 5)
                              {
                                        return "3";
                              }
                              if (ViewModel.Participants.Count == 1) 
                              {
                                        return "1";
                              }
                              return "2";
                              
                    }
                    
                    private async Task ToggleFullScreen(string participantId)
                    {
                              if (participantId == ViewModel.MeetingParticipant.Id) 
                              {
                                        var user_element = await JS.InvokeAsync<IJSObjectReference>("document.getElementById", $"user-video");
                                      if (user_element is not null) { await user_element.InvokeVoidAsync("requestFullscreen"); }
                              }
                              var element = await JS.InvokeAsync<IJSObjectReference>("document.getElementById", $"video-{participantId}");
                              if (element != null)
                              {
                                        try
                                        {
                                                  await element.InvokeVoidAsync("requestFullscreen");
                                        }
                                        catch
                                        {
                                        }
                              }
                    }
                    
                    protected override async Task OnAfterRenderAsync(bool firstRender)
                    {
                              await base.OnAfterRenderAsync(firstRender);

                              if (firstRender)
                              {
                                        JSModule = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/RoomComponent.razor.js");
                 
                                        await SetupRecordingStream();
                              }
                              //await JS.InvokeVoidAsync("lucide.createIcons");
                              await EnsurePresentation();
                              await MeetingService.ShowUserStream(ViewModel.MeetingParticipant.Id);
                              await MeetingService.ShowAllMembersStream();

                              
                              if (firstRender)
                              {
                                        AppLog.Log($"Checking if should start cloud recording on join... {ViewModel.MeetingSettings.CloudRecordOnJoin} ");
                                        if (ViewModel.MeetingSettings.CloudRecordOnJoin)
                                        {
                                                  if (ViewModel.MeetingParticipant.Id == ViewModel.Meeting.HostId)
                                                  {
                                                            await StartCloudRecording();
                                                  }
                                        }
                              }


                    }

                    public async Task SetupRecordingStream()
                    {
                             
                              if (RecordService is not null && MeetingService.CameraStream is not null )
                              {
                                        await RecordService.SetRecordingParameters(JS, ViewModel.MeetingParticipant.Id, DotNetObjectReference.Create(RecordService),2000);
                              }

                    }

                    public async Task CloudRecord()
                    {
                              if (RecordService is not null)
                              {
                                      //  RecordService.BaseUrl = baseurl;

                                        AppLog.Log("Fetching recording");

                                        AppLog.Log($"Invkoing JS StartCloudRecording {RecordService.IsCurrentlyRecording}");
                                        if (RecordService.IsCurrentlyRecording==true) 
                                        {
                                                  return;
                                        }
                                        if (MeetingService.MicAudioTrack is not null|| MeetingService.ScreenVideoTrack is not null || MeetingService.CameraVideoTrack is not null || MeetingService.ScreenAudioTrack is not null)
                                        {

                                                  var videoTrack= MeetingService.ScreenVideoTrack is not null ? MeetingService.ScreenVideoTrack : MeetingService.CameraVideoTrack;
                                                  var audioTrack= MeetingService.MicAudioTrack;
                                                 
                                                  await RecordService.StartRecordingSession();
                                                  await RecordService.AddUserStreams(ViewModel.MeetingParticipant.Id, audioTrack, videoTrack);
                                                  //await RecordService.SetP(ViewModel.Meeting.Id, ViewModel.MeetingParticipant.Id);//.Where(x => x.UserId == UserAuthService.Id).Select(x => x.Id).FirstOrDefault());
                                                  //// (ViewModel.FileName);
                                        }
                                        //await    RecordService.StartUpload(MeetSession.Meeting.Id,uploadUrl);
                              }
                              AppLog.Log($"Recording is null {RecordService is null} CloudRecordOnJoin: {ViewModel.MeetingSettings.CloudRecordOnJoin} {RecordService.IsCurrentlyRecording}");
                    }

                    public async Task StopRecording()
                    {
                              if (ViewModel is null)
                              {
                                        return;
                              }
                              if (ViewModel.IsRecording)
                              {
                                        if (RecordService is null)
                                        {
                                                  return;
                                        }
                                        // await RecordService.StopRecorder();
                                        ViewModel.IsRecording = false;

                                        await RecordService.StopRecordingSession();
                                        await ShowNotifyPopup("Meeting recording stopped and saved");
                              }

                    }

                    public async Task ShowNotifyPopup(string message) 
                    {
                           
                                        //await JSModule.InvokeVoidAsync("showNotifyPopup", message);
                                        await NotifyFunction.InvokeAsync(message);
                              
                    }

                    public async Task LocalRecord()
                    {
                              //  await RecordingModule.InvokeVoidAsync("StartLocalRecording", ViewModel.FileName, ViewModel.AudioEnabled, ViewModel.VideoEnabled);

                              await ShowNotifyPopup("The meeting is being recorded to local computer");

                    }


          }
}
