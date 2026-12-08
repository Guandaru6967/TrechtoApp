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

          public partial class RoomComponent : IAsyncDisposable
          {
                    bool hasFullScreen { get; set; } = false;
                    private bool _autoRecordOnJoinInProgress;
                    private bool _autoRecordOnJoinStarted;
                    private int _autoRecordOnJoinAttempts;
                    private DateTime _autoRecordOnJoinRetryAfterUtc = DateTime.MinValue;
                    private bool _recordingRecoveryAttempted;
                    private bool _recordingRecoveryInProgress;

                    bool ChatActive { get; set; } = false;
                    
                    IJSObjectReference? JSModule { get; set; }

                    [Parameter]
                    public string Username { get; set; } = string.Empty;

                    [Inject]
                    public MeetingRecordingSessionService? RecordService { get; set; }

                    [Inject]
                    IJSRuntime? JS { get; set; }

                    public string TextMessage { get; set; } = string.Empty;

                    public bool IsSavingRecording { get; set; } = false;

                    public async Task ToggleAudio()
                    {
                              try
                              {
                                        var microphoneEnabled = !ViewModel.MeetingParticipant.Mic;
                                        if (!await MeetingService.SetMicrophoneEnabled(microphoneEnabled))
                                        {
                                                  await ShowNotifyPopup("Microphone change was not completed. Check the meeting connection and try again.");
                                                  return;
                                        }
                                        ViewModel.MeetingParticipant.Mic = microphoneEnabled;
                                        var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);
                                        if (participant is not null) participant.IsAudioEnabled = microphoneEnabled;
                                        var member = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                                        if (member is not null) member.Mic = microphoneEnabled;
                                        await MeetingService.InvokeToggleMemberStream();
                                        await InvokeAsync(StateHasChanged);
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Microphone toggle failed safely: {ex.Message}");
                                        try { await ShowNotifyPopup("The meeting connection interrupted the microphone change. Please retry after reconnecting."); } catch { }
                              }
                    }

                    public async Task ToggleVideo()
                    {
                              try
                              {
                                        var cameraEnabled = !ViewModel.MeetingParticipant.Camera;
                                        if (cameraEnabled && ViewModel.MeetingParticipant.Screen) await MeetingService.StopScreenShare();
                                        if (!await MeetingService.SetCameraEnabled(cameraEnabled))
                                        {
                                                  await ShowNotifyPopup("Camera change was not completed. Check the meeting connection and try again.");
                                                  return;
                                        }
                                        ViewModel.MeetingParticipant.Camera = cameraEnabled;
                                        var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == ViewModel.MeetingParticipant.Id);
                                        var member = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == ViewModel.MeetingParticipant.Id);
                                        if (member is not null) member.Camera = cameraEnabled;
                                        if (participant is not null) participant.IsVideoEnabled = cameraEnabled;
                                        await MeetingService.InvokeToggleMemberStream();
                                        await InvokeAsync(StateHasChanged);
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Camera toggle failed safely: {ex.Message}");
                                        try { await ShowNotifyPopup("The meeting connection interrupted the camera change. Please retry after reconnecting."); } catch { }
                              }
                    }

                    bool IsGridMode { get; set; } = true;
                    // Once the user chooses a layout, ordinary rerenders must not force spotlight
                    // mode again merely because a presenter is active.
                    private bool _manualLayoutSelection;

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
                              if (string.IsNullOrWhiteSpace(participantid)) return;
                              var participant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == participantid);
                              if (participant is null) return;
                              SelectedParticipant = participant;
                              _manualLayoutSelection = true;
                              IsGridMode = false;
                              await InvokeAsync(StateHasChanged);
                    }

                    // Dedicated handler for the top-right grid/spotlight icon.
                    // Change the visible mode first; presenter lookup must never block the toggle.
                    public async Task ToggleMeetingLayout()
                    {
                              _manualLayoutSelection = true;
                              IsGridMode = !IsGridMode;
                              AppLog.Log($"[LAYOUT UI] Top-right layout button clicked; mode={(IsGridMode ? "grid" : "spotlight")}.");

                              if (!IsGridMode)
                              {
                                        try
                                        {
                                                  var presenterId = GetLatestActivePresenterId();
                                                  var presenter = string.IsNullOrWhiteSpace(presenterId)
                                                            ? null
                                                            : ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == presenterId);
                                                  if (presenter is not null)
                                                  {
                                                            SelectedParticipant = presenter;
                                                  }
                                                  else if (SelectedParticipant is null || !ViewModel.Participants.Any(x => x.ParticipantId == SelectedParticipant.ParticipantId))
                                                  {
                                                            SelectedParticipant = ViewModel.Participants.FirstOrDefault()
                                                                      ?? new ParticipantModel { ParticipantId = ViewModel.MeetingParticipant?.Id ?? string.Empty };
                                                  }
                                        }
                                        catch (Exception ex)
                                        {
                                                  // Keep spotlight mode even if participant selection metadata is temporarily incomplete.
                                                  AppLog.Log($"[LAYOUT UI] Spotlight selection failed after mode was changed: {ex.Message}");
                                        }
                              }

                              await InvokeAsync(StateHasChanged);
                    }

                    // Keep the parameterless name available to any existing in-component caller.
                    public Task ToggleView() => ToggleMeetingLayout();

                    public async Task SetSpotlightMode()
                    {
                              _manualLayoutSelection = true;
                              if (SelectedParticipant is null || !ViewModel.Participants.Any(x => x.ParticipantId == SelectedParticipant.ParticipantId))
                              {
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                              }
                              IsGridMode = false;
                              await InvokeAsync(StateHasChanged);
                    }

                    public async Task SetGridMode()
                    {
                              _manualLayoutSelection = true;
                              IsGridMode = true;
                              await InvokeAsync(StateHasChanged);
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
                              var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == participantid);
                              if (participant is null)
                              {
                                        AppLog.Log($"Cannot spotlight presenter {participantid}: participant is not in the active meeting list.");
                                        return;
                              }

                              participant.Screen = true;
                              RememberPresenter(participantid);
                              MemberPresenting = participantid;

                              // ToggleView is a mode toggle, not a presenter selector. Calling it
                              // from spotlight mode would switch back to grid when a newer participant
                              // starts sharing. Select the presenter directly and keep spotlight mode.
                              SelectedParticipant = ViewModel.Participants.FirstOrDefault(x => x.ParticipantId == participantid)
                                        ?? new ParticipantModel { ParticipantId = participantid };
                              IsGridMode = false;
                              await InvokeAsync(StateHasChanged);
                              if (RecordService is not null)
                              {
                                        await RecordService.PresentPeerStream(participantid);
                              }
                    }
                   
                    private async void MeetingServiceOnMemberPresenting(object? sender, ParticipantPresentingArgs e)
                    {
                              if (e.ToggleAction)
                              {
                                        var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == e.ParticipantId);
                                        if (participant is not null) participant.Screen = true;
                                        RememberPresenter(e.ParticipantId);
                                        MemberPresenting = e.ParticipantId;

                                        try
                                        {
                                                  if (_manualLayoutSelection)
                                                  {
                                                            // Keep the user's explicitly selected layout; recording can
                                                            // still switch to the active share without changing the UI.
                                                            if (RecordService is not null)
                                                                      await RecordService.PresentPeerStream(e.ParticipantId);
                                                  }
                                                  else
                                                  {
                                                            await OnPresent(e.ParticipantId);
                                                  }
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Failed to handle presenter {e.ParticipantId}: {exception.Message}");
                                        }

                                        if (!_manualLayoutSelection && !await MeetingService.HasMemberVideoElement(e.ParticipantId))
                                        {
                                                  AppLog.Log("Presenter video element is not rendered yet; retrying spotlight layout.");
                                                  _ = InvokeAsync(async () =>
                                                  {
                                                            await Task.Delay(TimeSpan.FromMilliseconds(500));
                                                            if (!_manualLayoutSelection && ViewModel.JoinedParticipants.Any(x => x.Id == e.ParticipantId && x.Screen))
                                                                      await OnPresent(e.ParticipantId);
                                                  });
                                        }
                                        else
                                        {
                                                  await InvokeAsync(StateHasChanged);
                                        }
                              }
                              else
                              {
                                        var participant = ViewModel.JoinedParticipants.FirstOrDefault(x => x.Id == e.ParticipantId);
                                        if (participant is not null) participant.Screen = false;
                                        _presentationStartOrder.RemoveAll(id => id == e.ParticipantId);

                                        var nextPresenterId = GetLatestActivePresenterId();
                                        if (_manualLayoutSelection)
                                        {
                                                  // A share stopping must not override the layout the user selected.
                                                  if (string.Equals(MemberPresenting, e.ParticipantId, StringComparison.Ordinal))
                                                            MemberPresenting = SelectedParticipant?.ParticipantId ?? string.Empty;
                                                  try
                                                  {
                                                            if (RecordService is not null)
                                                            {
                                                                      if (!string.IsNullOrWhiteSpace(nextPresenterId))
                                                                                await RecordService.PresentPeerStream(nextPresenterId);
                                                                      else
                                                                                await RecordService.PresentUserStream();
                                                            }
                                                  }
                                                  catch (Exception exception)
                                                  {
                                                            AppLog.Log($"Failed to restore recording source after share ended: {exception.Message}");
                                                  }
                                                  await InvokeAsync(StateHasChanged);
                                                  return;
                                        }

                                        // Keep spotlight on the most recently started share that is still active.
                                        if (!string.IsNullOrWhiteSpace(nextPresenterId))
                                        {
                                                  await OnPresent(nextPresenterId);
                                        }
                                        else
                                        {
                                                  IsGridMode = true;
                                                  MemberPresenting = string.Empty;
                                                  await InvokeAsync(StateHasChanged);
                                        }
                              }
                    }

                    public async Task RefreshMeeting() 
                    {
                              await MeetingService.RefreshMeetingPage();
                    }

                    public async Task ToggleScreenShare() 
                    {
                              try
                              {
                                        AppLog.Log($"Sharing video HasVideoProducer : {await MeetingService.HasVideoProducer()}");
                                        if (!MeetingService.IsScreenSharing)
                                        {
                                                  if (await MeetingService.SwapTracks("screen")) await MeetingService.ResumeVideoProducers();
                                                  else await ShowNotifyPopup("Screen sharing could not start because the meeting media connection is unavailable. Try again after reconnecting.");
                                        }
                                        else
                                        {
                                                  await MeetingService.StopScreenShare();
                                        }
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Screen-share toggle failed safely: {ex.Message}");
                                        try { await ShowNotifyPopup("The meeting connection interrupted screen sharing. Please retry after reconnecting."); } catch { }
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
                              _ = InvokeAsync(StateHasChanged);
                    }

                    public string MemberPresenting { get; set; } = string.Empty;

                    // Presentation order is explicit instead of relying on FirstOrDefault over the
                    // participant list. Each new share moves that participant to the end (latest).
                    private readonly List<string> _presentationStartOrder = new();

                    private void RememberPresenter(string participantId)
                    {
                              if (string.IsNullOrWhiteSpace(participantId)) return;
                              _presentationStartOrder.RemoveAll(id => id == participantId);
                              _presentationStartOrder.Add(participantId);
                    }

                    private string? GetLatestActivePresenterId()
                    {
                              var activePresenterIds = ViewModel.JoinedParticipants
                                        .Where(x => x.Screen)
                                        .Select(x => x.Id)
                                        .ToHashSet(StringComparer.Ordinal);

                              for (var index = _presentationStartOrder.Count - 1; index >= 0; index--)
                              {
                                        if (activePresenterIds.Contains(_presentationStartOrder[index]))
                                        {
                                                  return _presentationStartOrder[index];
                                        }
                              }

                              // When entering an already-running meeting there may be no local
                              // history yet. Use the last active presenter from the current snapshot,
                              // not the first, so re-renders do not pin the earliest sharer forever.
                              return ViewModel.JoinedParticipants.LastOrDefault(x => x.Screen)?.Id;
                    }

                    private async void  OnMemberStreamToggle(object? sender, EventArgs e)
                    {
                              //StateHasChanged();//   throw new NotImplementedException();

                              await InvokeAsync(StateHasChanged);
                    }

                    private void OnMeetingLoaded(object? sender, EventArgs e)
                    {
                              _ = InvokeAsync(StateHasChanged);
                    }

                    private void OnMemberTrackReady(object? sender, Services.ParticipantTrackReadyArgs e)
                    {
                              // The track has already been stored in the view model. Schedule a
                              // render on Blazor's dispatcher; OnAfterRender will attach it once the
                              // corresponding <video>/<audio> sink exists in the DOM.
                              _ = InvokeAsync(StateHasChanged);
                    }

                    private void OnMemberLeft(object? sender, EventArgs e)
                    {
                              if (e is ParticipantLeftArgs leftArgs)
                              {
                                        _presentationStartOrder.RemoveAll(id => id == leftArgs.ParticipantId);
                              }

                              if (!ViewModel.JoinedParticipants.Any(x => x.Id == MemberPresenting) && !IsGridMode)
                              {
                                        var nextPresenterId = GetLatestActivePresenterId();
                                        if (!string.IsNullOrWhiteSpace(nextPresenterId))
                                        {
                                                  _ = InvokeAsync(async () => await OnPresent(nextPresenterId));
                                                  return;
                                        }

                                        MemberPresenting = string.Empty;
                                        SelectedParticipant = ViewModel.Participants.FirstOrDefault();
                              }
                              _ = InvokeAsync(StateHasChanged);
                    }

                    private void OnMemberJoined(object? sender, EventArgs e)
                    {
                              _ = InvokeAsync(StateHasChanged);
                    }

                    public async Task EnsurePresentation()
                    {
                              if (_manualLayoutSelection) return;
                              var presenterId = GetLatestActivePresenterId();
                              if (!string.IsNullOrWhiteSpace(presenterId) &&
                                  (IsGridMode || SelectedParticipant?.ParticipantId != presenterId))
                              {
                                        await OnPresent(presenterId);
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
                                        // UI/media setup must not be blocked by an optional recording-module failure.
                                        // Keep full-screen initialization separate so either failure is isolated.
                                        try
                                        {
                                                  JSModule = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/RoomComponent.razor.js");
                                                  await JSModule.InvokeVoidAsync("InitializeFullScreenButtons");
                                        }
                                        catch (Exception ex)
                                        {
                                                  AppLog.Log($"Room UI JavaScript initialization failed; continuing meeting media setup: {ex.Message}");
                                        }

                                        try
                                        {
                                                  await SetupRecordingStream();
                                        }
                                        catch (Exception ex)
                                        {
                                                  AppLog.Log($"Recording module initialization failed; meeting media will continue: {ex.Message}");
                                        }
                              }
                              //await JS.InvokeVoidAsync("lucide.createIcons");
                              // Attempt all media rendering steps independently. A presentation/layout
                              // failure or a local-stream display error must not stop remote streams.
                              try
                              {
                                        await EnsurePresentation();
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Presentation layout setup failed: {ex.Message}");
                              }

                              try
                              {
                                        await MeetingService.ShowUserStream(ViewModel.MeetingParticipant.Id);
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Local user stream display failed: {ex.Message}");
                              }

                              try
                              {
                                        await MeetingService.ShowAllMembersStream();
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"Remote member stream display failed: {ex.Message}");
                              }

                              // A full browser refresh creates a new MediaRecorder instance. If this
                              // host was already recording manually (ROJ disabled), ask the server
                              // whether the previous acknowledged session is still recoverable.
                              // This check never creates a recording when none exists.
                              if (!ViewModel.MeetingSettings.CloudRecordOnJoin &&
                                        ViewModel.MeetingParticipant.Id == ViewModel.Meeting.HostId &&
                                        RecordService is not null && !_recordingRecoveryAttempted && !_recordingRecoveryInProgress)
                              {
                                        _recordingRecoveryAttempted = true;
                                        _recordingRecoveryInProgress = true;
                                        _ = ResumeExistingRecordingAfterRefreshAsync();
                              }

                              // Start ROJ only after the resume-only check is complete. This avoids
                              // racing a recovered recording against a brand-new recording start.
                              if (ViewModel.MeetingSettings.CloudRecordOnJoin && !_recordingRecoveryInProgress &&
                                        ViewModel.MeetingParticipant.Id == ViewModel.Meeting.HostId &&
                                        RecordService is not null &&
                                        !_autoRecordOnJoinInProgress &&
                                        !_autoRecordOnJoinStarted &&
                                        _autoRecordOnJoinAttempts < 3 &&
                                        DateTime.UtcNow >= _autoRecordOnJoinRetryAfterUtc &&
                                        !RecordService.IsCurrentlyRecording)
                              {
                                        _autoRecordOnJoinInProgress = true;
                                        _autoRecordOnJoinAttempts++;
                                        _ = StartAutoRecordingOnJoinAsync();
                              }
                    }

                    private async Task ResumeExistingRecordingAfterRefreshAsync()
                    {
                              try
                              {
                                        AppLog.Log("[REC] Checking for a recoverable recording after the host rejoined the meeting.");
                                        var resumed = await RecordService!.StartRecordingSession(
                                                  ViewModel.MeetingParticipant.Id,
                                                  MeetingService.MicAudioTrack,
                                                  MeetingService.CameraVideoTrack,
                                                  resumeOnly: true);
                                        if (resumed)
                                        {
                                                  _autoRecordOnJoinStarted = true;
                                                  ViewModel.IsRecording = true;
                                                  AppLog.Log("[REC] Existing recording resumed after full meeting-page refresh.");
                                                  await InvokeAsync(StateHasChanged);
                                        }
                              }
                              catch (Exception ex)
                              {
                                        AppLog.Log($"[REC] Could not resume the previous recording after refresh: {ex.Message}");
                              }
                              finally
                              {
                                        _recordingRecoveryInProgress = false;
                                        try { await InvokeAsync(StateHasChanged); }
                                        catch (ObjectDisposedException) { }
                                        catch (InvalidOperationException) { }
                              }
                    }

                    private async Task StartAutoRecordingOnJoinAsync()
                    {
                              try
                              {
                                        AppLog.Log($"ROJ recording startup attempt {_autoRecordOnJoinAttempts}/3.");
                                        await StartCloudRecording();
                                        _autoRecordOnJoinStarted = RecordService?.IsCurrentlyRecording == true || ViewModel.IsRecording;
                                        if (!_autoRecordOnJoinStarted)
                                        {
                                                  _autoRecordOnJoinRetryAfterUtc = DateTime.UtcNow.AddSeconds(30);
                                                  AppLog.Log("ROJ startup did not confirm recording; next retry delayed by 30 seconds.");
                                        }
                              }
                              catch (Exception ex)
                              {
                                        _autoRecordOnJoinRetryAfterUtc = DateTime.UtcNow.AddSeconds(30);
                                        AppLog.Log($"ROJ recording startup failed (attempt {_autoRecordOnJoinAttempts}/3); retry delayed: {ex.Message}");
                              }
                              finally
                              {
                                        _autoRecordOnJoinInProgress = false;
                                        try { await InvokeAsync(StateHasChanged); }
                                        catch (ObjectDisposedException) { }
                                        catch (InvalidOperationException) { }
                              }
                    }

                    public async Task SetupRecordingStream()
                    {
                              // The recording mixer itself does not require camera capture. Initialize it
                              // independently so Roj can start even if camera permissions/device are absent.
                              if (RecordService is not null)
                              {
                                        await RecordService.SetRecordingParameters(JS, ViewModel.MeetingParticipant.Id, DotNetObjectReference.Create(RecordService), 2000);
                              }
                    }

                    public async Task CloudRecord()
                    {
                              if (RecordService is not null)
                              {
                                      //  RecordService.BaseUrl = baseurl;

                                        AppLog.Log("Fetching recording");

                                        AppLog.Log($"Invkoing JS StartCloudRecording {RecordService?.IsCurrentlyRecording}");
                                        if (RecordService.IsCurrentlyRecording==true) 
                                        {
                                                  return;
                                        }
                                        // Roj recording's baseline is always the recorder's camera. Only a remote
                                        // participant's active screen share may replace this source.
                                        var videoTrack = MeetingService.CameraVideoTrack;
                                        var audioTrack = MeetingService.MicAudioTrack;

                                        // Prime the local recorder tracks before MediaRecorder starts. The
                                        // service also seeds all existing remote audio consumers and then
                                        // continues attaching audio from participants who join later.
                                        await RecordService.StartRecordingSession(ViewModel.MeetingParticipant.Id, audioTrack, videoTrack);
                                        //await    RecordService.StartUpload(MeetSession.Meeting.Id,uploadUrl);
                              }
                              AppLog.Log($"Recording is null {RecordService is null} CloudRecordOnJoin: {ViewModel.MeetingSettings.CloudRecordOnJoin} {RecordService?.IsCurrentlyRecording}");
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

                    // The room is intentionally unmounted while host-first participants wait.
                    // Unsubscribe so stale component instances cannot keep reacting to media
                    // events or try to render after the opaque waiting screen has replaced them.
                    public async ValueTask DisposeAsync()
                    {
                              MeetingService.OnMemberTrackReady -= OnMemberTrackReady;
                              MeetingService.OnMemberJoined -= OnMemberJoined;
                              MeetingService.OnMemberLeft -= OnMemberLeft;
                              MeetingService.OnScreenStreamReady -= OnScreenStreamReady;
                              MeetingService.OnMeetingLoaded -= OnMeetingLoaded;
                              MeetingService.OnMemberStreamToggle -= OnMemberStreamToggle;
                              MeetingService.OnMemberPresenting -= MeetingServiceOnMemberPresenting;
                              MeetingService.OnChatMessage -= OnChatMessage;
                              MeetingService.OnDisconnected -= MeetingServiceOnDisconnect;
                              MeetingService.OnReconnecting -= MeetingServiceOnReconnecting;
                              MeetingService.OnReconnected -= MeetingServiceOnReconnected;

                              if (RecordService is not null)
                              {
                                        RecordService.OnRecording -= OnRecordRTCConnected;
                              }

                              if (JSModule is not null)
                              {
                                        try { await JSModule.DisposeAsync(); }
                                        catch (JSDisconnectedException) { }
                                        catch (ObjectDisposedException) { }
                              }
                    }

          }
}
