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

                    public async Task GetCameraTrack() 
                    {
                              await JSModule!.InvokeVoidAsync("LoadCamera");
                    }

                    public async Task GetMicTrack() 
                    {
                              await JSModule!.InvokeVoidAsync("LoadMic");
                    }

                    public async Task GetScreenVideoTrack() 
                    {
                    }

                    public async Task ProduceVideoTrack(IJSObjectReference track) 
                    {
                              try
                              {
                                        await JSModule.InvokeVoidAsync("ProduceVideoTrack", track);
                              }
                              catch { }
                    }

                    public async Task ProduceAudioTrack(IJSObjectReference track)
                    {
                              if (track is not null)
                              {

                                        await JSModule.InvokeVoidAsync("ProduceAudioTrack", track);
                              }
                    }
                    public async Task CloseDevice() 
                    {
                              await JSModule.InvokeVoidAsync("CloseDevice");
                    }
                    public async Task CloseAllTransports() 
                    {
                               await JSModule.InvokeVoidAsync("CloseAllTransports");
                    }
                    public async Task CloseTrack(IJSObjectReference track) 
                    {
                              await JSModule.InvokeVoidAsync("CloseTrack",track);
                         
                    }
                  
                   

                    public async Task CreateDeviceAsync()
                    {
                              
                              await JSModule!.InvokeVoidAsync("CreateDevice");
                    }
                    public async Task CloseConsumer(string producerid) 
                    {
                              await JSModule!.InvokeVoidAsync("CloseConsumerOfProducerId", producerid);
                    }
                    public async Task ProcessTransportParamsAsync(bool isreceiver,string transportparams) 
                    {
                              if (isreceiver)
                              {
                                        await CreateRecvTransportAsync(transportparams);
                                        RecvTransportAvailable = true;
                              }
                              else
                              {
                                        await CreateSendTransportAsync(transportparams);
                 
                                        SendTransportAvailable = true;
                              }
                             
                    }

                    public async Task LoadDeviceAsync(string rtpCapabilities)
                    {
                              await JSModule!.InvokeVoidAsync("LoadDeviceRtpCapabilities", rtpCapabilities);
                    }

                    public async Task<string> CreateSendTransportAsync(string options)
                    {
                              return await JSModule!.InvokeAsync<string>("CreateSendTransport", options);
                    }

                    public async Task ShowUserStream(string participantid)
                    {
                              if (CameraStream is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", CameraStream,participantid);
                              }
                              if(ScreenStream is not null) 
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", ScreenStream, participantid);
                              }
                    }
                    public async Task ShowMemberVideoTrack(IJSObjectReference track,string participantid) 
                    {
                              await JSModule.InvokeVoidAsync("AttachMemberVideoTrack", track,participantid);
                    }
                    public async Task ShowMemberAudioTrack(IJSObjectReference track,string participantid) 
                    {
                              await JSModule.InvokeVoidAsync("AttachMemberAudioTrack", track, participantid);
                    }
                    public async Task ShowAllMembersStream() 
                    {
                              try
                              {
                                        foreach (var participant in MeetingVM!.MemberTracks)
                                        {
                                                  if (participant.Kind == "audio")
                                                  {
                                                            await ShowMemberAudioTrack(participant.TrackJSObject, participant.ParticipantId);
                                                  }
                                                  else if (participant.Kind == "video")
                                                  {
                                                            await ShowMemberVideoTrack(participant.TrackJSObject, participant.ParticipantId);
                                                  }
                                        }
                              }
                              catch { }
                    }
                    public async Task<string?> GetRtpCapabilites() 
                    {
   
                              return await JSModule.InvokeAsync<string?>("GetRtpCapabilities");
                    }

                    public async Task<string> CreateRecvTransportAsync(string options)
                    {
                              
                              return await JSModule.InvokeAsync<string>("CreateRecvTransport", options);
                    }
                    public async Task CloseVideoProducers() 
                    {
                              await JSModule.InvokeVoidAsync("CloseVideoProducers");
                    }
                    public async Task CloseAllConsumers()
                    {
                              await JSModule!.InvokeVoidAsync("CloseAllConsumers");
                    }
                    public async Task CloseAllProducers() 
                    {
                              
                              await JSModule!.InvokeVoidAsync("CloseAllProducers");
                    }
                    public async Task CloseAudioProducers()
                    {
                              await JSModule!.InvokeVoidAsync("CloseAudioProducers");
                    }
                    public async Task SwapVideoProducer(IJSObjectReference stream) 
                    {
                              await JSModule!.InvokeVoidAsync("SwapVideoTracks",stream);
                    }
                    public async Task ToggleVideoTracks(bool action) 
                    {
                              await JSModule!.InvokeVoidAsync("ToggleVideoTracks", CameraStream is null?ScreenStream:CameraStream,action);
                    }
                    public async Task ToggleCameraTrack(bool action)
                    {
                              await JSModule!.InvokeVoidAsync("ToggleVideoTracks", CameraStream, action);
                    }
                    public async Task PauseAudioProducers() 
                    {
                              await JSModule!.InvokeVoidAsync("PauseAudioProducer");
                    }
                    public async Task NotifyMeetingDisconnect() 
                    {
                              await JSModule!.InvokeVoidAsync("NotifyDisconnected");
                    }
                    public async Task RegisterNetworkEvents() 
                    {
                              await JSModule!.InvokeVoidAsync("RegisterNetworkEvents");
                    }
                    public async Task ResumeAudioProducers()
                    {
                              await JSModule!.InvokeVoidAsync("ResumeAudioProducer");
                    }
                    public async Task<bool> HasMemberVideoElement(string participantid) 
                    {
                              return await JSModule!.InvokeAsync<bool>("HasMemberVideoElement", participantid);
                    }
                    public async Task PauseVideoProducers()
                    {
                              await JSModule!.InvokeVoidAsync("PauseVideoProducer");
                    }
                    public async Task ResumeVideoProducers()
                    {
                              await JSModule!.InvokeVoidAsync("ResumeVideoProducer");
                    }
                    public async Task ToggleAudioTracks(bool action) 
                    {
                              await JSModule!.InvokeVoidAsync("ToggleAudioTracks", CameraStream,action);
                    }
                    public async Task  GetUserMediaAsync(string audiodevice,string videodevice,bool offset=true) 
                    {
                              if(JSModule is null) 
                              {
                                        return ;
                              }
                              if(CameraStream is not null) 
                              {
                                        await CameraStream.DisposeAsync();
                                        CameraStream = null;
                              }
                              if (offset)
                              {
                                        CameraStream = await JSModule.InvokeAsync<IJSInProcessObjectReference?>("OpenMediaStream", MeetingVM.MeetingParticipant.Mic, MeetingVM.MeetingParticipant.Camera, audiodevice, videodevice);
                                        //Console.WriteLine($"stream : {stream}");
                              }
                              else 
                              {
                                        CameraStream = await JSModule.InvokeAsync<IJSInProcessObjectReference?>("OpenMediaStreamWithoutOffset", true,true,audiodevice, videodevice);

                              }
                    }
               
                    public async Task  GetUserMediaAsync(bool audio, bool video)
                    {
                              await JSModule!.InvokeVoidAsync("StartUserMedia", audio, video);
                    }
                    public async Task SwapVideoProducerTrack(IJSObjectReference track)
                    {
                              await JSModule!.InvokeVoidAsync("SwapVideoTracks", track);
                    }
                    public async Task<bool> HasVideoProducer() 
                    {
                              return await JSModule!.InvokeAsync<bool>("HasVideoProducer");
                    }
                    
                               public async Task<bool> HasAudioProducer()
                    {
                              return await JSModule!.InvokeAsync<bool>("HasAudioProducer");
                    }
                    public async Task<IJSObjectReference> GetScreenShareMediaAsync() 
                    {
                              return await JSModule!.InvokeAsync<IJSObjectReference>("StartScreenShare");
                    }
                    //, bool video,IJSObjectReference usermedia,bool addusermedia=true)=> await JSModule.InvokeAsync<IJSObjectReference>("StartScreenShare", audio, video,usermedia,addusermedia);

                    public async Task  ProduceAudioAsync(IJSObjectReference stream)
                    {
                               await JSModule!.InvokeVoidAsync("ProduceAudio", stream);
                    }
                    public async Task ToggleVideoProducer(bool action) 
                    {
                              await JSModule!.InvokeVoidAsync("ToggleVideoProducer", action);
                    }
                    public async Task ToggleAudioProducer(bool action)
                    {
                              await JSModule!.InvokeVoidAsync("ToggleAudioProducer", action);
                    }
                    public async Task CloseCameraStream() 
                    {
                              await JSModule!.InvokeVoidAsync("CloseStream", CameraStream);
                    }
                    public async Task CloseScreenStream()
                    {
                              await JSModule!.InvokeVoidAsync("CloseStream", ScreenStream);
                    }
                    public async Task<IJSObjectReference> OpenMic() 
                    {
                       /*       try
                              {*/
                                        return await JSModule!.InvokeAsync<IJSObjectReference>("LoadMic");
                             /* }
                              catch { return null; }*/
                            
                    }
                    public async Task  OpenCamera() 
                    {
                               await JSModule!.InvokeAsync<IJSObjectReference>("LoadCamera");
                    }

                    public async Task ProduceVideoAsync(IJSObjectReference stream)
                    {
                             await JSModule!.InvokeVoidAsync("ProduceVideo", stream);
                    }

                    public async Task CreateConsumerAsync(string participantid, string kind, string consumerid, string producerid, string options)
                    {
                              Console.WriteLine("CreatingConsumerAsync .....");
                               await JSModule!.InvokeVoidAsync("CreateConsumer", participantid, kind, consumerid, producerid, options);
                              Console.WriteLine("Executed Create consumer");
                    }
                              
                   public async ValueTask DisposeAsync()
                              {
                                        if (JSModule != null)
                                                  await JSModule.DisposeAsync();
                              }
                    
          }
}
