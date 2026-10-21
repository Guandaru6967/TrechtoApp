using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.Threading.Tasks;

namespace TrechtoStreamSDK.Client.Pages
{
          public partial  class TestingComponent
          {
                    [Inject]
                    IJSRuntime? JS { get; set; }

                    IJSObjectReference? JSModule { get; set; }

                    bool isRecording = false;
                    protected override async Task OnAfterRenderAsync(bool firstRender)
                    {
                              await  base.OnAfterRenderAsync(firstRender);
                              if (firstRender) 
                              {
                                        await LoadJSModule();
                                        await StartRecording();
                              }
                              await LoadVideo();
                    }
                    public async Task LoadJSModule() 
                    {
                              JSModule = await JS!.InvokeAsync<IJSObjectReference>("import", "./Pages/TestingComponent.razor.js");
                    }
                    public async Task AddScreen() 
                    {
                              await JSModule!.InvokeVoidAsync("AddScreen");
                              StateHasChanged();
                    }
                    public async Task RemoveScreen()
                    {
                              await JSModule!.InvokeVoidAsync("RemoveScreen");
                              StateHasChanged();
                    }
                    public async Task AddCamera() 
                    {
                              await JSModule!.InvokeVoidAsync("AddCamera");
                              StateHasChanged();
                    }
                    public async Task RemoveCamera() 
                    {
                              await JSModule!.InvokeVoidAsync("RemoveCamera");
                              StateHasChanged();
                    }
                    public async Task AddMic()
                    {
                              await JSModule!.InvokeVoidAsync("AddMic");
                              StateHasChanged();
                    }
                    public async Task RemoveMic()
                    {
                              await JSModule!.InvokeVoidAsync("RemoveMic");
                              StateHasChanged();
                    }
                    public async Task StartRecording() 
                    {
                            isRecording = true;
                           await   JSModule!.InvokeVoidAsync("StartRecorder");
                              StateHasChanged();
                    }
                    public async Task StopRecording() 
                    {
                              isRecording = false;
                              await JSModule!.InvokeVoidAsync("StopRecorder",Guid.NewGuid().ToString().Replace("-",""));
                              StateHasChanged();
                    }
                    public async Task LoadVideo() 
                    {
                              await JSModule!.InvokeVoidAsync("LoadVideo");

                    }
                    public async Task ToggleRecording() 
                    {
                              if(isRecording) 
                              {
                                        await StopRecording();
                              }
                              else 
                              {
                                        await StartRecording();
                              }
                    }
          }
}
