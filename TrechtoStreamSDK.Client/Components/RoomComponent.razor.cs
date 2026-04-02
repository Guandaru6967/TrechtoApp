using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using StreamingSDK.Domain.Entities;
using TrechtoStreamSDK.Client.Services;
using static System.Net.Mime.MediaTypeNames;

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

          public partial class RoomComponent
          {
                    bool hasFullScreen { get; set; } = false;
                    bool ChatActive { get; set; } = false;
                    [Inject]
                    IJSRuntime JS { get; set; }
                    IJSObjectReference? JSModule { get; set; }
                    [Parameter]
                    public string Username { get; set; } = string.Empty;
                  
                    public async Task ToggleAudio()
                    {
                              //await 
                              if (ViewModel.MeetingParticipant.Mic) 
                              {
                                        await MeetingService.PauseAudioProducers();
                              }
                              else 
                              {
                                        await MeetingService.ResumeAudioProducers();
                              }
                              ViewModel.MeetingParticipant.Mic =!ViewModel.MeetingParticipant.Mic;
                              var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);

                              if (participant is not null)
                              {
                                        participant.IsAudioEnabled = ViewModel.MeetingParticipant.Mic;
                              }
                              var member = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                              if (member is not null)
                              {
                                        member.Mic = ViewModel.MeetingParticipant.Mic;
                              }
                              await MeetingService.ToggleAudioTracks(ViewModel.MeetingParticipant.Mic);
                              //OnStreamToggle?.Invoke(this, new EventArgs());
                              await MeetingService.InvokeToggleMemberStream();
                              await InvokeAsync(StateHasChanged);
                    }

                    public async Task ToggleVideo()
                    {
                              if (ViewModel.MeetingParticipant.Camera)
                              {
                                        await MeetingService.PauseVideoProducers();
                              }
                              else
                              {
                                        await MeetingService.ResumeVideoProducers();
                              }
                             var participant= ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);
                             
                              ViewModel.MeetingParticipant.Camera = !ViewModel.MeetingParticipant.Camera;

                              var member=ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                              if(member is not null) 
                              {
                                        member.Camera = ViewModel.MeetingParticipant.Camera;
                                    
                              }
                              if (participant is not null) 
                              {
                                        participant.IsVideoEnabled = ViewModel.MeetingParticipant.Camera;
                              }
                              await MeetingService.ToggleVideoTracks(ViewModel.MeetingParticipant.Camera);
                   
                              await MeetingService.InvokeToggleMemberStream();
                              StateHasChanged();
                    }


                    bool IsGridMode { get; set; } = true;
                    [Inject]
                    NavigationManager NavManager { get; set; }
                    public async Task LoadPage()
                    {

                    }                    
                    public async Task ToggleView(string participantid) 
                    {
                              SelectedParticipant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == participantid);
                              await SetSpotlightMode();
                    }
                    public async Task SetSpotlightMode() 
                    {
                              if (SelectedParticipant == null) 
                              {
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                              }
                              IsGridMode = false;
                              StateHasChanged();
                    }
                    public async Task SetGridMode() 
                    {
                              IsGridMode = true;
                              StateHasChanged();
                    }
                    public async Task ToggleView()
                    {
                              
                     
                              if (SelectedParticipant == null)
                              {
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                              }
                              IsGridMode = !IsGridMode;
                              StateHasChanged();
                    }
                    public ParticipantModel SelectedParticipant { get; set; } = new ParticipantModel();
                    public MeetingParticipantEntity? SelectedMember => ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == SelectedParticipant.ParticipantId);
                    private async Task ToggleChat() 
                    {
                              await JSModule.InvokeVoidAsync("toggleChat");
                              StateHasChanged();
                    }
                    
                    protected override async Task OnInitializedAsync()
                    {
                              await base.OnInitializedAsync();
                              MeetingService.OnMemberTrackReady += OnMemberTrackReady;
                              MeetingService.OnMemberJoined += OnMemberJoined;
                              MeetingService.OnMemberJoined += OnMemberLeft;
                              MeetingService.OnScreenStreamReady += OnScreenStreamReady;
                              MeetingService.OnMeetingLoaded += OnMeetingLoaded;
                              MeetingService.OnMemberTrackReady += MeetingService_OnMemberTrackReady;
                              MeetingService.OnMemberStreamToggle += OnMemberStreamToggle;
                              MeetingService.OnMemberPresenting += MeetingService_OnMemberPresenting;
                              
                             // Test();
                    }

                    private async void MeetingService_OnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {

                              //  throw new NotImplementedException();
                              if (e.ToggleAction)
                              {
                                        if (e.ParticipantId != SelectedParticipant.ParticipantId)
                                        {
                                                  //SelectedParticipant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == e.ParticipantId);
                                                  await ToggleView(e.ParticipantId);
                                                  StateHasChanged();
                                        }
                              }
                              else 
                              {
                                        IsGridMode = true;
                              }
                    }

                    public async Task OpenScreenShare() 
                    {
                              if (MeetingService.ScreenVideoTrack is null)
                              {
                                        await MeetingService.SwapTracks("screen");
                              }
                              else 
                              {
                                        if(MeetingService.CameraVideoTrack is not null) 
                                        {
                                                  await MeetingService.SwapTracks("camera");
                                        }
                              }
                    }

                    public async Task LeaveMeeting() 
                    {
                              await MeetingService.LeaveMeeting();
                    }
                    private void MeetingService_OnMemberTrackReady(object? sender, ParticipantTrackReadyArgs e)
                    {
                              //throw new NotImplementedException();
                              StateHasChanged();
                    }

                    private async void  OnMemberStreamToggle(object? sender, EventArgs e)
                    {
                              //StateHasChanged();//   throw new NotImplementedException();

                              await InvokeAsync(StateHasChanged);
                    }

                    private void OnMeetingLoaded(object? sender, EventArgs e)
                    {
                              StateHasChanged();
                    }

                    private void OnMemberTrackReady(object? sender, Services.ParticipantTrackReadyArgs e)
                    {
                              StateHasChanged();
                    }

                    
                    private void OnMemberLeft(object? sender, EventArgs e)
                    {
                              StateHasChanged();
                    }


                    private void OnMemberJoined(object? sender, EventArgs e)
                    {
                              StateHasChanged();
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
                    
                    private string GetGridClasses()
                    {
                              int count = ViewModel.Participants.Count;

                              if (SelectedParticipant != null || count == 1)
                              {
                                        return "w-5xl md:w-2/3 lg:w-5xl object-cover aspect-video mx-auto";
                              }
                              else if (count == 2)
                              {
                                        return "grid grid-cols-2 w-full gap-4";
                              }
                              else if (count > 2 && count < 5)
                              {
                                        return "grid grid-cols-2 md:grid-cols-2 gap-4 w-4xl";
                              }
                              else
                              {
                                        // Use auto-rows-min so each row sizes to its content.
                                        // Use a sensible max-height so overflow-y-auto actually scrolls.
                                        // Increase gap to avoid clamped rows.
                                        var baseClasses = "grid grid-cols-3 md:grid-cols-3 auto-rows-min lg:grid-cols-3 gap-6 overflow-y-auto overflow-x-hidden w-full";
                                        // Prefer max-h (viewport-relative) for predictable scrolling; fallback to h-3/4 when you need that.
                                        return baseClasses + (ChatActive == false ? " max-h-[80vh]" : " max-h-[80vh]");
                              }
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
                                        await element.InvokeVoidAsync("requestFullscreen");
                              }
                    }
                    
                    protected override async Task OnAfterRenderAsync(bool firstRender)
                    {
                              await base.OnAfterRenderAsync(firstRender);

                              if (firstRender)
                              {
                                        JSModule = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/RoomComponent.razor.js");    
                              }
                              //await JS.InvokeVoidAsync("lucide.createIcons");
                              
                              await MeetingService.ShowUserStream(ViewModel.MeetingParticipant.Id);
                              await MeetingService.ShowAllMembersStream();
                    }

                    
          }
}
