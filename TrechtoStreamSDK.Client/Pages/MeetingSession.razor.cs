using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TrechtoStreamSDK.Client.Services;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Pages
{
          public partial class MeetingSession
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

                    [SupplyParameterFromQuery]
                    public bool Roj { get; set; } = true;

                    protected override async Task OnParametersSetAsync()
                    {
                              await base.OnParametersSetAsync();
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
                                        ViewModel.MeetingSettings.CloudRecordOnJoin = Roj;
                                        StateHasChanged();
                                        
                              }
                    }

          }
}
