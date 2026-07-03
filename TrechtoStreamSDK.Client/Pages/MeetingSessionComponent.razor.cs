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

                    protected override async Task OnParametersSetAsync()
                    {
                              await base.OnParametersSetAsync();
#if DEBUG
                              BaseUrl = "https://gonad-overboard-unexposed.ngrok-free.dev/";// "http://localhost:5181/";
                              RecordService!.SetBaseUrl(BaseUrl);
#elif RELEASE
                              BaseUrl = "https://trechtostreamapp-csc5cvfnfqeseqhw.southindia-01.azurewebsites.net/";
                              RecordService.SetBaseUrl(BaseUrl);
                              //BaseUrl = "https://82a6-105-163-2-133.ngrok-free.app/";
#endif
                              if (BaseUrl != string.Empty)
                              {
                                        MeetingService.BaseUrl = BaseUrl;
                                        RecordService.SetBaseUrl(BaseUrl);
                              }
                          /*    if (Sm) 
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
                                        StateHasChanged();
                              };
                              MeetingService.OnMemberJoined += (sender,e) =>
                              {
                                        StateHasChanged();

                              };
                              MeetingService.OnMemberLeft += (sender, e) =>
                              {
                                        StateHasChanged();

                              };
                              MeetingService.OnMemberToggleStream += (sender, e) =>
                              {

                                        StateHasChanged();
                              };
                              MeetingService.OnUserJoined += (sender, e) =>
                              {

                                        StateHasChanged();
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
                                        ViewModel.IsWaitingRoom = false;
                                        await MeetingService.JoinMeeting(string.Empty, UserId);
                                        AppLog.Log();
                                        //Remove for exported component and Ensure its there for Azure hosted

/*#if RELEASE
                                        ViewModel.MeetingSettings.CloudRecordOnJoin = Roj;

#endif*/

#if DEBUG
                                        ViewModel.MeetingSettings.CloudRecordOnJoin = Roj;
#endif
                                        StateHasChanged();
                                        
                              }
                    }

          }
}
