using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                          
                              
                    IJSObjectReference? JSModule { get; set; }

                    public async Task InitJSAsync(IJSObjectReference jsmodule)
                              {

                              JSModule = jsmodule;
                                        
                              Console.WriteLine(JSModule);
                              Console.WriteLine(JSModule is null);
                              }

                    public async Task CreateDeviceAsync()
                    {
                              
                              await JSModule.InvokeVoidAsync("CreateDevice");
                    }

                    public async Task ProcessTransportParamsAsync(bool isreceiver,string transportparams) 
                    {
                              if (isreceiver)
                              {
                                        await CreateRecvTransportAsync(transportparams);
                              }
                              else
                              {
                                        await CreateSendTransportAsync(transportparams);
                              }
                             
                    }

                    public async Task LoadDeviceAsync(string rtpCapabilities)
                    {
                              
                              await JSModule.InvokeVoidAsync("LoadDeviceRtpCapabilities", rtpCapabilities);
                    }

                    public async Task<string> CreateSendTransportAsync(string options)
                    {
                         
                              return await JSModule.InvokeAsync<string>("CreateSendTransport", options);
                    }

                    public async Task<string> GetRtpCapabilites() 
                    {
   
                              return await JSModule.InvokeAsync<string>("GetRtpCapabilities");
                    }

                    public async Task<string> CreateRecvTransportAsync(string options)
                    {
                              
                              return await JSModule.InvokeAsync<string>("CreateRecvTransport", options);
                    }

                    public async Task<IJSObjectReference> GetUserMediaAsync(string audiodevice,string videodevice) 
                    {
                              if(JSModule is null) 
                              {
                                        return null;
                              }
                              return await JSModule.InvokeAsync<IJSObjectReference>("OpenMediaDevices",audiodevice,videodevice);
                    }
                   public async Task<IJSObjectReference> GetUserMediaAsync(bool audio,bool video)=> await JSModule.InvokeAsync<IJSObjectReference>("StartUserMedia", audio,video);

                   public async Task<IJSObjectReference> GetScreenShareMediaAsync() 
                    {
                              return await JSModule.InvokeAsync<IJSObjectReference>("StartScreenShare");
                    }
                    //, bool video,IJSObjectReference usermedia,bool addusermedia=true)=> await JSModule.InvokeAsync<IJSObjectReference>("StartScreenShare", audio, video,usermedia,addusermedia);

                    public async Task<string> ProduceAudioAsync(IJSObjectReference stream)
                    {
                              return await JSModule.InvokeAsync<string>("ProduceAudio", stream);
                    }

                    public async Task<string> ProduceVideoAsync(IJSObjectReference stream)
                    {
                          return   await JSModule.InvokeAsync<string>("ProduceVideo", stream);
                    }

                    public async Task<string> CreateConsumerAsync(string options)
                    {
                              return await JSModule.InvokeAsync<string>("CreateConsumer", options);
                    }
                              
                   public async ValueTask DisposeAsync()
                              {
                                        if (JSModule != null)
                                                  await JSModule.DisposeAsync();
                              }
                    
          }
}
