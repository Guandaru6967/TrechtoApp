using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Pages
{
          public partial class MeetingSessionComponent
          {
                    [Inject]
                    IJSRuntime JS { get; set; }
                    [Inject]
                    MeetingViewModel ViewModel { get; set; }

                    [Inject]
                    MeetingRoomService MeetingService { get; set; }

                    [Parameter]
                    public string UserId { get; set; } = string.Empty;
                    [Parameter]
                    public string MeetingId { get; set; }=string.Empty;
                    [Parameter]
                    public string UserName { get; set; } = string.Empty;

                    [Parameter]
                    public string BaseUrl { get; set; } = string.Empty;
                    [Parameter]
                    public string FallBackUrl { get; set; } = string.Empty;

                    [SupplyParameterFromQuery]
                    public bool Roj { get; set; } = true;
                    [Inject]
                    MeetingRecordingSessionService? RecordService { get; set; }

                    private string _lastRouteSessionKey = string.Empty;
                    private string WaitingRoomComponentKey => $"{MeetingId}\u001f{UserId}\u001f{MeetingService.SkipWaitingRoomRegistration}";

                    protected override async Task OnParametersSetAsync()
                    {
                              Console.WriteLine("v0.2.5");
                              await base.OnParametersSetAsync();
                              // MeetingViewModel is shared with the room service. Reset admission
                              // state when this page is opened for a new route/session so a stale
                              // IsWaitingRoom=false from a previous meeting cannot render the room
                              // before the server admits this connection.
                              var routeSessionKey = $"{MeetingId}\u001f{UserId}";
                              if (!string.Equals(_lastRouteSessionKey, routeSessionKey, StringComparison.Ordinal))
                              {
                                        _lastRouteSessionKey = routeSessionKey;
                                        MeetingService.BeginMeetingRoute();
                                        ViewModel.IsWaitingRoom = true;
                                        ViewModel.IsJoining = false;
                                        ViewModel.IsHostWaiting = false;
                                        ViewModel.Participants.Clear();
                                        ViewModel.JoinedParticipants.Clear();
                                        ViewModel.MemberTracks.Clear();
                              }
#if DEBUG
                              BaseUrl = "https://t60lls6x-5000.eun1.devtunnels.ms/";// "http://localhost:5181/";
#elif RELEASE
                              BaseUrl = "https://meet.trechto.in/";
                                //BaseUrl = "https://g2wjls04-5000.euw.devtunnels.ms/";
#endif
                              RecordService!.SetBaseUrl(BaseUrl);
                              if (BaseUrl != string.Empty)
                              {
                                        MeetingService.BaseUrl = BaseUrl;
                                        RecordService.SetBaseUrl(BaseUrl);
                              }
                              /* if (Sm) 
                              {
                                        ViewModel.IsStudentMode = true;
                                        ViewModel.Meeting.IsHostFirstProtocol = true;
                              }*/
                              MeetingService.FallBackUrl = FallBackUrl;
                              ViewModel.Meeting.Id = MeetingId;
                              
                    }
                    protected override void OnInitialized()
                    {
                              base.OnInitialized();
                              MeetingService.OnMeetingLoaded += (sender, e) =>
                              {
                                        _ = InvokeAsync(StateHasChanged);
                              };
                              MeetingService.OnMemberJoined += (sender,e) =>
                              {
                                        _ = InvokeAsync(StateHasChanged);
                              };
                              MeetingService.OnMemberLeft += (sender, e) =>
                              {
                                        _ = InvokeAsync(StateHasChanged);
                              };
                              MeetingService.OnMemberToggleStream += (sender, e) =>
                              {
                                        _ = InvokeAsync(StateHasChanged);
                              };
                              MeetingService.OnUserJoined += (sender, e) =>
                              {
                                        _ = InvokeAsync(StateHasChanged);
                              };
                              MeetingService.OnMeetingJoined += (sender, e) =>
                              {


                              }; 
                    }
                    protected override async  Task OnAfterRenderAsync(bool firstRender)
                    {
    
                              await  base.OnAfterRenderAsync(firstRender);
                              if (firstRender) 
                              {
                                     
                              }
                    }
                    public async Task JoinRoomFunction() 
                    {
                              if (ViewModel.IsJoining == false)
                              {
                                       
                                        ViewModel.IsJoining = true;
                                        await InvokeAsync(StateHasChanged);
                                        try
                                        {
                                                  await MeetingService.JoinMeeting(string.Empty, UserId);
                                        }
                                        catch
                                        {
                                                  ViewModel.IsJoining = false;
                                                  await InvokeAsync(StateHasChanged);
                                                  throw;
                                        }
                                        //Remove for exported component and Ensure its there for Azure hosted

                                        //SER
#if RELEASE
                                        ViewModel.MeetingSettings.CloudRecordOnJoin = Roj;
#endif

#if DEBUG
                                        ViewModel.MeetingSettings.CloudRecordOnJoin = Roj;
#endif

                                        StateHasChanged();
                                        
                              }
                    }
                   

          }
}
