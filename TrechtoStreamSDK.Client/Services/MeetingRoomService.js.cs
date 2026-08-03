using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using System.Text.Json;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    [JSInvokable]
                    public async Task LoadCameraVideoTrack(IJSObjectReference track) 
                    {
                              CameraVideoTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs { Kind = "video", ParticipantId = MeetingVM!.MeetingParticipant.Id, Track = track });
                    }
                    [JSInvokable]
                    public async Task LoadScreenVideoTrack(IJSObjectReference track)
                    {
                              ScreenVideoTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs { Kind = "video", ParticipantId = MeetingVM!.MeetingParticipant.Id, Track = track });
                    }
                    [JSInvokable]
                    public async Task LoadScreenAudioTrack(IJSObjectReference track)
                    {
                              ScreenAudioTrack = track;
                    }
                    [JSInvokable]
                    public async Task LoadMicAudioTrack(IJSObjectReference track)
                    {
                              MicAudioTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs { Kind = "video", ParticipantId = MeetingVM!.MeetingParticipant.Id, Track = track });
                    }
                    [JSInvokable]
                    public bool OnBeforePageUnload()
                    {
                              return MeetingVM!.IsRecording && !(connection!.State==HubConnectionState.Connected);
                    }
                    [JSInvokable]
                    public async Task SetMemberResolution(string participantid,int width,int height) 
                    {
                              var participant=MeetingVM!.MemberTracks.FirstOrDefault(x => x.ParticipantId == participantid);
                              if(participant is not null) 
                              {
                                        participant.Width = width;
                                        participant.Height = height;
                              }
                    }
                    [JSInvokable]
                    public async Task SetUserResolution(int width, int height)
                    {
                              Width = width;
                              Height = height;
                    }
                    [JSInvokable]
                    public async Task OnOnline() 
                    {

                    }
                    [JSInvokable]
                    public async Task OnOffline() 
                    {

                    }

                    [JSInvokable]
                    public async Task OnCloseCameraJS() 
                    {
                              MeetingVM!.MeetingParticipant.Camera = false;
                              await InvokeToggleMemberStream();
                    }

                    [JSInvokable]
                    public async Task OnScreenVideoTrackEnded() 
                    {
                              MeetingVM!.MeetingParticipant.Screen = false;
                              
                              await InvokeMemberPresenting(false);
                    }
                    [JSInvokable]
                    public async Task SetVideoState(bool state) 
                    {
                              MeetingVM!.MeetingParticipant.Camera = state;
                              await InvokeToggleMemberStream();
                              AppLog.Log($"Meeting Camera state {state}");
                              
                    }
                    [JSInvokable]
                    public async Task SetFailedScreenShareState() 
                    {
                              await InvokeMemberPresenting(false);
                    }
                    [JSInvokable]
                    public async Task SetAudioState(bool state)
                    {
                              MeetingVM!.MeetingParticipant.Mic = state;
                    }
                    [JSInvokable]
                    public async Task AddMemberTrack(string participantid, string kind, string consumerid, string producerid, IJSObjectReference track)
                    {
                              AppLog.Log($"Adding member track  {track is null} of type {kind} {track}  participantid  : {participantid} participants : {JsonSerializer.Serialize(MeetingVM!.Participants.Select(x=>x.ParticipantId).ToList())} {JsonSerializer.Serialize(MeetingVM!.Participants.Where(x => x.ParticipantId==participantid).ToList())} ");
                              var participant = MeetingVM.Participants.Where(x => x.ParticipantId == participantid).FirstOrDefault();
                              if (participant is null)
                              {
                                        //  throw new Exception("Participant is null .....");
                                        return;
                              }
                              AppLog.Log($" Participant : {JsonSerializer.Serialize(participant)}");
                              participant.Connecting = false;
                        
                              if(participant.ProducerTracks is null) 
                              {
                                        return;
                              }
                              if (participant!.ProducerTracks!.AudioProducerId == producerid || participant!.ProducerTracks!.SecondaryAudioProducerId == producerid || participant!.ProducerTracks!.VideoProducerId == producerid)
                              {
                                        participant.Connected = true;

                              }
                              MeetingVM.MemberTracks.Add(new MemberTracks { Kind = kind, TrackJSObject = track, ParticipantId = participantid, ProducerId = producerid });
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs { Kind = kind, ParticipantId = participantid, Track = track });
                              MeetingVM.IsJoining = MeetingVM.Participants.All(x => x.Connected);
                              OnMeetingLoaded?.Invoke(this, new EventArgs());
                              AppLog.Log($"IsJoinedMeeting  :{kind} isjoining : {MeetingVM.IsJoining}"  );
                    }
                    [JSInvokable]
                    public async Task RequestNewSendTransport()
                    {
                              await InvokeCreateSendTransport(); // hits the SFU, gets a genuinely fresh transport + params
                                                                 // then re-trigger whichever produce call was pending (camera/mic/screen)
                    }
                    [JSInvokable]
                    public async Task OnTrackDisposed(string participantid,string kind,string trackid) 
                    {
                              var member_track = MeetingVM!.MemberTracks.Where(x => x.Kind == kind && x.ParticipantId == participantid).FirstOrDefault();
                              if(member_track is not null) 
                              {
                                        MeetingVM.MemberTracks.Remove(member_track);
                              }
                              OnMemberTrackDisposed?.Invoke(this, new ParticipantTrackDisposeArgs { Kind = kind, ParticipantId = participantid });

                    }
                    [JSInvokable]
                    public async Task OnUserTrackDisposed(string kind,string trackid) 
                    {
                             var meetingparticipant= MeetingVM.MemberTracks.Where(x => x.Kind == kind && x.ParticipantId==MeetingVM.MeetingParticipant.Id).FirstOrDefault();
                              OnMemberTrackDisposed?.Invoke(this, new ParticipantTrackDisposeArgs { Kind = kind, ParticipantId = MeetingVM.MeetingParticipant.Id });
                    }
                    [JSInvokable]
                    public async Task ForwardDTLSParams(bool isreceiver, string dtlsparams)
                    {
                              AppLog.Log($"Forwarding DTLS paramerters  {isreceiver} ");

                              await connection.InvokeAsync("ForwardDTLSParamaters", new DtlsParametersRequest
                              {
                                        DtlsParameters = dtlsparams,
                                        IsReceiver = isreceiver,
                                        MeetingId = MeetingVM.Meeting.Id,
                                        ParticipantId = MeetingVM.MeetingParticipant.Id
                              });
                    }
                    [JSInvokable]
                    public async Task OnProducerPause(string participantid)
                    {
                              AppLog.Log($"{participantid} has been paused");
                              OnMemberTrackPause?.Invoke(this, new EventArgs { });
                    }
                    [JSInvokable]
                    public async Task OnProducerResume(string participantid)
                    {
                              AppLog.Log($"{participantid} has been resumed");
                              OnMemberTrackResume?.Invoke(this, new EventArgs { });
                    }
                    [JSInvokable]
                    public async Task LoadScreenStream(IJSObjectReference stream) 
                    {
                              AppLog.Log("Loaded ScreenStream");
                              ScreenStream = stream;
                    }
                    [JSInvokable]
                    public async Task SetSendTransportState(bool state) 
                    {
                              SendTransportAvailable = false;
                    }
                    [JSInvokable]
                    public async Task LoadUserStream(IJSObjectReference stream)
                    {
                              AppLog.Log("Loaded CameraStream");
                              CameraStream = stream;
                    }
                    [JSInvokable]
                    public async Task SetVideoProducerAvailability(bool active) 
                    {
                              VideoProducerAvailable = active;
                    }
                    [JSInvokable]
                    public async Task SetSenderTransportAvailability(bool active)
                    {
                              SendTransportAvailable = active;
                              if (active)
                              {
                                        await StreamUserMedia();
                                        await StreamScreenMedia();
                              }
                    }
                    [JSInvokable]
                    public async Task NotifyServerProducerStopped(string producerid,string kind) 
                    {
                              if (connection is not null)
                              {
                                        if (connection.State != HubConnectionState.Connected) 
                                        {
                                                  return;
                                        }
                                        await connection.InvokeAsync("NotifyServerProducerStopped", producerid, kind);
                              }
                              if (!SendTransportAvailable)
                              
                              {
                                        await InvokeCreateSendTransport();
                              }
                              if (kind == "video")
                              {
                                        if (SendTransportAvailable)
                                        {

                                                  if (MeetingVM!.MeetingParticipant.Screen)
                                                  {
                                                            if (ScreenVideoTrack is not null)
                                                            {
                                                                      await ProduceVideoAsync(ScreenVideoTrack);
                                                            }
                                                  }
                                                  else if (MeetingVM!.MeetingParticipant.Camera)
                                                  {
                                                            if (CameraVideoTrack is not null)
                                                            {
                                                                      await ProduceVideoAsync(CameraVideoTrack);
                                                            }
                                                  }
                                                  else
                                                  {
                                                            if (CameraVideoTrack is not null)
                                                            {
                                                                      await ProduceVideoAsync(CameraVideoTrack);
                                                            }
                                                  }

                                        }
                              }
                              else if (kind == "audio")
                              {
                                        if (MeetingVM!.MeetingParticipant.Mic)
                                        {
                                                  await OpenMic();
                                        }
                                        if (SendTransportAvailable)
                                        {

                                                  if (MicAudioTrack is not null)
                                                  {
                                                            await ProduceAudioAsync(MicAudioTrack);
                                                  }
                                        }
                                        else 
                                        {

                                        }
                              }
                    }
                    [JSInvokable]
                    public async Task SetReceiverTransportAvailability(bool active)
                    {
                              RecvTransportAvailable = active;
                              if (active)
                              {
                                        await InvokeGetParticipantProducers();
                              }
                    }
                    [JSInvokable]
                    public async Task OnMicAudioTrackClose() 
                    {
                              
                    }
                    [JSInvokable]
                    public async Task OnDeviceError(string error,string device) 
                    {
                              OnMediaDeviceError?.Invoke(this, new DeviceErrorArgs { ErrorTitle = "Error opening " + device, ErrorMessage = error });
                    }
                    [JSInvokable]
                    public async Task OnScreenAudioTrackClose()
                    {
                    }
                    [JSInvokable]
                    public async Task OnCameraVideoTrackClose() 
                    {
                    }
                    [JSInvokable]
                    public async Task OnScreenVideoTrackClose()
                    {
                    }
                    [JSInvokable]
                    public async Task CleanStreams() 
                    {
                              if(CameraStream is not null) 
                              {
                                        await CameraStream.DisposeAsync();
                                        CameraStream = null;
                              }

                              if (ScreenStream is not null)
                              {
                                        await ScreenStream.DisposeAsync();
                                        ScreenStream = null;
                              }
                    }
          }
}
