using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    IJSObjectReference? JSModule { get; set; }
                    private readonly SemaphoreSlim _memberTrackAttachmentGate = new(1, 1);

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
                              await JSModule!.InvokeVoidAsync("ProduceVideoTrack", track);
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
                                        // Ask for a fresh producer snapshot first, then drain announcements
                                        // which arrived while mediasoup-client was creating this transport.
                                        await InvokeGetParticipantProducers();
                                        await DrainPendingProducerAnnouncementsAsync();
                              }
                              else
                              {
                                        await CreateSendTransportAsync(transportparams);
                 
                                        SendTransportAvailable = true;
                              }
                             
                    }

                    private async Task DrainPendingProducerAnnouncementsAsync()
                    {
                              if (!RecvTransportAvailable || MeetingVM is null) return;

                              ProducerAvailableEventResponse[] pending;
                              lock (PendingProducerAnnouncementsLock)
                              {
                                        pending = PendingProducerAnnouncements.Values.ToArray();
                              }
                              if (pending.Length == 0) return;

                              var rtpCapabilities = await GetRtpCapabilites();
                              if (string.IsNullOrWhiteSpace(rtpCapabilities))
                              {
                                        AppLog.Log("Cannot drain queued producer announcements because RTP capabilities are not ready.");
                                        return;
                              }

                              foreach (var announcement in pending)
                              {
                                        if (announcement.ParticipantId == MeetingVM.MeetingParticipant.Id || string.IsNullOrWhiteSpace(announcement.ProducerId))
                                        {
                                                  lock (PendingProducerAnnouncementsLock) PendingProducerAnnouncements.Remove(announcement.ProducerId);
                                                  continue;
                                        }
                                        try
                                        {
                                                  await InvokeCreateConsumer(announcement.ParticipantId, rtpCapabilities, announcement.ProducerId, announcement.Kind);
                                                  lock (PendingProducerAnnouncementsLock) PendingProducerAnnouncements.Remove(announcement.ProducerId);
                                        }
                                        catch (Exception exception)
                                        {
                                                  AppLog.Log($"Could not consume queued producer {announcement.ProducerId} from participant {announcement.ParticipantId}: {exception.Message}");
                                        }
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
                              if (MeetingVM!.MeetingParticipant.Screen && ScreenVideoTrack is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", ScreenVideoTrack, participantid);
                              }
                              else if (MeetingVM.MeetingParticipant.Camera && CameraVideoTrack is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", CameraVideoTrack, participantid);
                              }
                              else if (ScreenStream is not null && MeetingVM.MeetingParticipant.Screen)
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", ScreenStream, participantid);
                              }
                              else if (CameraStream is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("AttachUserStream", CameraStream, participantid);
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
                              if (JSModule is null || MeetingVM is null)
                              {
                                        return;
                              }

                              // Blazor may call OnAfterRender again while an earlier interop call is
                              // still running. Serialize attachment passes and enumerate a snapshot;
                              // SignalR track callbacks can mutate MemberTracks between awaits.
                              await _memberTrackAttachmentGate.WaitAsync();
                              try
                              {
                                        var tracks = MeetingVM.MemberTracks.ToArray();
                                        foreach (var memberTrack in tracks)
                                        {
                                                  if (memberTrack?.TrackJSObject is null || string.IsNullOrWhiteSpace(memberTrack.ParticipantId))
                                                  {
                                                            continue;
                                                  }

                                                  // Skip stale snapshot entries replaced/removed while a
                                                  // previous interop await yielded to SignalR callbacks.
                                                  var isStillCurrent = MeetingVM.MemberTracks.Any(current =>
                                                            current.TrackId == memberTrack.TrackId &&
                                                            current.ProducerId == memberTrack.ProducerId &&
                                                            current.ParticipantId == memberTrack.ParticipantId &&
                                                            current.Kind == memberTrack.Kind);
                                                  if (!isStillCurrent)
                                                  {
                                                            continue;
                                                  }

                                                  try
                                                  {
                                                            if (memberTrack.Kind == "audio")
                                                            {
                                                                      await ShowMemberAudioTrack(memberTrack.TrackJSObject, memberTrack.ParticipantId);
                                                            }
                                                            else if (memberTrack.Kind == "video")
                                                            {
                                                                      await ShowMemberVideoTrack(memberTrack.TrackJSObject, memberTrack.ParticipantId);
                                                            }
                                                  }
                                                  catch (JSDisconnectedException)
                                                  {
                                                            // The renderer or JS runtime may be going away while reconnecting.
                                                  }
                                                  catch (ObjectDisposedException)
                                                  {
                                                            // A consumer can end while a snapshot is being attached.
                                                  }
                                                  catch (JSException exception)
                                                  {
                                                            AppLog.Log($"JS could not attach {memberTrack.Kind} track for participant {memberTrack.ParticipantId}: {exception.Message}");
                                                  }
                                                  catch (Exception exception)
                                                  {
                                                            AppLog.Log($"Failed to attach {memberTrack.Kind} track for participant {memberTrack.ParticipantId}: {exception.Message}");
                                                  }
                                        }
                              }
                              finally
                              {
                                        _memberTrackAttachmentGate.Release();
                              }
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
                    public async Task CloseAllProducersForReconnect()
                    {
                              await JSModule!.InvokeVoidAsync("CloseAllProducersForReconnect");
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
                              if (CameraVideoTrack is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("SetTrackEnabled", CameraVideoTrack, action);
                              }
                    }
                    public async Task<bool> SetMicrophoneEnabled(bool enabled)
                    {
                              if (enabled && MicAudioTrack is null)
                              {
                                        await OpenMic();
                              }
                              if (MicAudioTrack is null)
                              {
                                        return !enabled;
                              }

                              await JSModule!.InvokeVoidAsync("SetTrackEnabled", MicAudioTrack, enabled);
                              if (enabled)
                              {
                                        await ProduceAudioTrack(MicAudioTrack);

                                        // The track can be the same object that existed while muted, so no
                                        // LoadMicAudioTrack callback fires on unmute. Re-notify recording so
                                        // it can ensure this track is in the mix and resume its AudioContext.
                                        OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                                        {
                                                  Kind = "audio",
                                                  ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                                  Track = MicAudioTrack,
                                                  IsScreen = false
                                        });
                              }
                              return true;
                    }
                    public async Task<bool> SetCameraEnabled(bool enabled)
                    {
                              if (enabled && CameraVideoTrack is null)
                              {
                                        await OpenCamera();
                              }
                              if (CameraVideoTrack is null)
                              {
                                        return !enabled;
                              }

                              await JSModule!.InvokeVoidAsync("SetTrackEnabled", CameraVideoTrack, enabled);
                              if (enabled)
                              {
                                        if (await HasVideoProducer())
                                        {
                                                  await SwapVideoProducerTrack(CameraVideoTrack);
                                        }
                                        else
                                        {
                                                  await ProduceVideoTrack(CameraVideoTrack);
                                        }
                              }
                              return true;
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
                              if (MicAudioTrack is not null)
                              {
                                        await JSModule!.InvokeVoidAsync("SetTrackEnabled", MicAudioTrack, action);
                              }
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
                    public async Task StartScreenShareAsync() 
                    {
                              await JSModule!.InvokeVoidAsync("StartScreenShare");
                    }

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
                    public async Task<IJSObjectReference?> OpenMic() 
                    {
                       /*       try
                              {*/
                                        return await JSModule!.InvokeAsync<IJSObjectReference>("LoadMic");
                             /* }
                              catch { return null; }*/
                            
                    }
                    public async Task OpenCamera()
                    {
                              try
                              {
                                        await JSModule!.InvokeVoidAsync("LoadCamera");
                              }
                              catch (Exception exception)
                              {
                                        OnMediaDeviceError?.Invoke(this, new DeviceErrorArgs
                                        {
                                                  ErrorTitle = "Error opening camera",
                                                  ErrorMessage = exception.Message
                                        });
                              }
                    }

                    public async Task ProduceVideoAsync(IJSObjectReference stream)
                    {
                             await JSModule!.InvokeVoidAsync("ProduceVideo", stream);
                    }

                    public async Task CreateConsumerAsync(string participantid, string kind, string consumerid, string producerid, string options)
                    {
                              Console.WriteLine($"CreatingConsumerAsync for user {participantid} of kind {kind} targeting producer id {producerid}");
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
