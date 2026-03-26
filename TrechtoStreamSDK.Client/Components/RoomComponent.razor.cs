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
                  
                    public async Task ToggleAudio(string participantid)
                    {

                    }
                    public async Task ToggleVideo(string participantid)
                    {

                    }
                    MeetingSession MeetSession { get; set; } = new MeetingSession();
                    
                    public async Task JoinMeeting()
                    {
                              //await JS.InvokeVoidAsync("SdkTest");
                              //        await JS.InvokeAsync<JoinResult>("MeetingRoomFunctions.JoinMeeting", MeetSession.MeetingId, "USR-212", MeetSession.SecureCode, new UserMeetingSettings{AudioEnabled=true,VideoEnabled=true,VideoQuality="sd",PreferredCamera=""});
                    }
                    bool IsGridMode { get; set; } = true;
                    public async Task ToggleView()
                    {
                              if (IsGridMode)
                              {
                                       await JSModule.InvokeVoidAsync("setSpotlightMode");
                              }
                              else
                              {
                                        await JSModule.InvokeVoidAsync("setGridMode"); 
                              }
                              IsGridMode = !IsGridMode;
                              StateHasChanged();
                    }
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
                              MeetingService.OnScreenStreamReady += OnScreenStreamReady;
                              Test();
                    }

                    private void OnMemberTrackReady(object? sender, Services.ParticipantTrackReadyArgs e)
                    {
                              
                    }

                    private void OnMemberJoined(object? sender, EventArgs e)
                    {
                              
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
    }
};
                              ViewModel.JoinedParticipants = ViewModel.Participants.Select(x =>
                              new MeetingParticipantEntity
                              {
                                        Camera = true,
                                        Mic = true,
                                        Id = x.ParticipantId,
                                        UserName = "USR-3242",

                              }).ToList() ;
                    }

                    protected override async Task OnAfterRenderAsync(bool firstRender)
                    {
                              await base.OnAfterRenderAsync(firstRender);

                              if (firstRender)
                              {
                                        
                                        JSModule = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/RoomComponent.razor.js");
                                        
                                        // var meetsess = await MeetingService.CreateRoom(Username);
                                        MeetSession.SecureCode = "jwzT9MHiKYlf";//meetsess.secureCode;
                                        MeetSession.MeetingId = "smmn0hz1410482e7";//meetsess.roomName;
                                        await JoinMeeting();
                              }
                    }
          }
}
