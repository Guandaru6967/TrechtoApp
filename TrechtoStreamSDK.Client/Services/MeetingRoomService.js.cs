using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;
using System.IO;
using System.Net.WebSockets;
using System.Net.Http;
using StreamingSDK.Application.MediaSfuDefinitions.Requests;
using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using System.Text.Json;
using System.Collections.Concurrent;
using TrechtoStreamSDK.Client.ViewModels;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class MeetingRoomService
          {
                    // Tracks whether a notified producer represents screen-share media.
                    // A concurrent map is used because SignalR callbacks may overlap.
                    private readonly ConcurrentDictionary<string, bool> _producerIsScreen = new(StringComparer.Ordinal);

                    [JSInvokable]
                    public async Task LoadCameraVideoTrack(IJSObjectReference track) 
                    {
                              CameraVideoTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                              {
                                        Kind = "video", ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                        Track = track, IsScreen = false
                              });
                    }
                    [JSInvokable]
                    public async Task LoadScreenVideoTrack(IJSObjectReference track)
                    {
                              ScreenVideoTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                              {
                                        Kind = "video", ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                        Track = track, IsScreen = true
                              });
                    }
                    [JSInvokable]
                    public async Task LoadScreenAudioTrack(IJSObjectReference track)
                    {
                              ScreenAudioTrack = track;
                              OnLocalScreenAudioTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                              {
                                        Kind = "audio", ParticipantId = MeetingVM!.MeetingParticipant.Id,
                                        Track = track, IsScreen = true
                              });
                    }
                    [JSInvokable]
                    public async Task LoadMicAudioTrack(IJSObjectReference track)
                    {
                              MicAudioTrack = track;
                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs { Kind = "audio", ParticipantId = MeetingVM!.MeetingParticipant.Id, Track = track });
                    }
                    [JSInvokable]
                    public bool OnBeforePageUnload()
                    {
                              return MeetingVM!.IsRecording && !(connection!.State==HubConnectionState.Connected);
                    }
                    [JSInvokable]
                    public Task SetMemberResolution(string participantid, int width, int height)
                    {
                              if (width <= 0 || height <= 0 || MeetingVM is null)
                              {
                                        return Task.CompletedTask;
                              }

                              // A participant has separate audio and video MemberTracks. Do not
                              // accidentally attach the dimensions to whichever track happened
                              // to be inserted first (often audio).
                              var videoTrack = MeetingVM.MemberTracks.LastOrDefault(x =>
                                        x.ParticipantId == participantid && x.Kind == "video");
                              if (videoTrack is null || (videoTrack.Width == width && videoTrack.Height == height))
                              {
                                        return Task.CompletedTask;
                              }

                              videoTrack.Width = width;
                              videoTrack.Height = height;
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              return Task.CompletedTask;
                    }

                    [JSInvokable]
                    public Task SetUserResolution(int width, int height)
                    {
                              if (width > 0 && height > 0 && (Width != width || Height != height))
                              {
                                        Width = width;
                                        Height = height;
                                        OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              }
                              return Task.CompletedTask;
                    }
                    [JSInvokable]
                    public async Task OnOnline() 
                    {

                    }
                    [JSInvokable]
                    public async Task OnOffline() 
                    {

                    }
                    public event EventHandler OnSendTransportDisconnected;

                    [JSInvokable]
                    public async Task SendTransportDisconnected() 
                    {
                              OnSendTransportDisconnected?.Invoke(this, EventArgs.Empty);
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
                              if (MeetingVM!.MeetingParticipant.Screen)
                              {
                                        await StopScreenShare();
                              }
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
                              await StopScreenShare();
                    }
                    [JSInvokable]
                    public async Task SetAudioState(bool state)
                    {
                              MeetingVM!.MeetingParticipant.Mic = state;
                    }
                    [JSInvokable]
                    public async Task AddMemberTrack(string participantid, string kind, string consumerid, string producerid, string trackid, IJSObjectReference track)
                    {
                              if (MeetingVM is null || track is null || string.IsNullOrWhiteSpace(participantid) || string.IsNullOrWhiteSpace(kind))
                              {
                                        if (track is not null)
                                        {
                                                  try { await track.DisposeAsync(); } catch { }
                                        }
                                        return;
                              }

                              AppLog.Log($"Adding member track kind={kind}, participant={participantid}, producer={producerid}, consumer={consumerid}");

                              // A producer can be announced before JoinedParticipants/Participants
                              // have been reconciled on this client. Never discard its consumer track
                              // just because the UI model arrived a little later.
                              var joinedParticipant = MeetingVM.JoinedParticipants.FirstOrDefault(x => x.Id == participantid);
                              var participant = MeetingVM.Participants.FirstOrDefault(x => x.ParticipantId == participantid);
                              if (participant is null)
                              {
                                        participant = new ParticipantModel
                                        {
                                                  ParticipantId = participantid,
                                                  IsAudioEnabled = joinedParticipant?.Mic ?? kind == "audio",
                                                  IsVideoEnabled = joinedParticipant is not null
                                                            ? joinedParticipant.Camera || joinedParticipant.Screen
                                                            : kind == "video",
                                                  Connected = false,
                                                  Connecting = true,
                                                  ProducerTracks = new ParticipantProducerTracks { ParticipantId = participantid }
                                        };
                                        MeetingVM.Participants.Add(participant);
                              }
                              participant.ProducerTracks ??= new ParticipantProducerTracks { ParticipantId = participantid };
                              participant.Connecting = false;

                              // Keep producer metadata in sync if the first notification won a race
                              // with the meeting's producer snapshot.
                              if (kind == "audio")
                              {
                                        if (participant.ProducerTracks.AudioProducerId != producerid &&
                                            participant.ProducerTracks.SecondaryAudioProducerId != producerid)
                                        {
                                                  if (string.IsNullOrWhiteSpace(participant.ProducerTracks.AudioProducerId))
                                                  {
                                                            participant.ProducerTracks.AudioProducerId = producerid;
                                                  }
                                                  else if (string.IsNullOrWhiteSpace(participant.ProducerTracks.SecondaryAudioProducerId))
                                                  {
                                                            participant.ProducerTracks.SecondaryAudioProducerId = producerid;
                                                  }
                                        }
                              }
                              else if (kind == "video")
                              {
                                        participant.ProducerTracks.VideoProducerId = producerid;
                              }

                              participant.Connected = true;

                              // Replace a stale track record for this producer instead of accumulating
                              // duplicates after refresh/reconsume. Mutate before awaiting disposal so
                              // other callbacks never see a half-updated record.
                              var existingIndex = MeetingVM.MemberTracks.FindIndex(x =>
                                        x.ParticipantId == participantid && x.ProducerId == producerid && x.Kind == kind);
                              IJSObjectReference? staleTrack = null;
                              var isScreen = _producerIsScreen.TryGetValue(producerid, out var producerIsScreen) && producerIsScreen;
                              var newTrack = new MemberTracks
                              {
                                        Kind = kind,
                                        TrackJSObject = track,
                                        ParticipantId = participantid,
                                        ProducerId = producerid,
                                        TrackId = trackid,
                                        IsScreen = isScreen
                              };
                              if (existingIndex >= 0)
                              {
                                        staleTrack = MeetingVM.MemberTracks[existingIndex].TrackJSObject;
                                        MeetingVM.MemberTracks[existingIndex] = newTrack;
                              }
                              else
                              {
                                        MeetingVM.MemberTracks.Add(newTrack);
                              }

                              if (staleTrack is not null && !ReferenceEquals(staleTrack, track))
                              {
                                        try { await staleTrack.DisposeAsync(); }
                                        catch (Exception exception) { AppLog.Log($"Could not dispose replaced track reference: {exception.Message}"); }
                              }

                              OnMemberTrackReady?.Invoke(this, new ParticipantTrackReadyArgs
                              {
                                        Kind = kind,
                                        ParticipantId = participantid,
                                        ProducerId = producerid,
                                        IsScreen = isScreen,
                                        Track = track
                              });

                              lock (ConsumerProducerRequestsLock)
                              {
                                        ConsumerProducerRetryCounts.Remove(producerid);
                              }
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              AppLog.Log($"Member track stored: participant={participantid}, kind={kind}, total={MeetingVM.MemberTracks.Count}");
                    }
                    [JSInvokable]
                    public async Task ResumeConsumer(string consumerId)
                    {
                              if (MeetingVM is null || connection is null ||
                                  connection.State != HubConnectionState.Connected ||
                                  string.IsNullOrWhiteSpace(consumerId))
                              {
                                        AppLog.Log($"Cannot resume consumer {consumerId}: meeting connection is not ready.");
                                        return;
                              }

                              // The SFU consumer remains paused until the browser has created its
                              // local consumer and registered the track with the meeting view model.
                              await connection.InvokeAsync("ResumeConsumer", MeetingVM.Meeting.Id,
                                        MeetingVM.MeetingParticipant.Id, consumerId);
                    }

                    [JSInvokable]
                    public async Task RequestNewSendTransport()
                    {
                              // A closed send transport is a sign that this participant's media path
                              // may be out of sync with the SFU. Reset BOTH directions so the server
                              // cannot reuse an already-connected WebRtcTransport ID for a new browser
                              // transport, then rebuild the active producer/consumer lists from a clean state.
                              SendTransportAvailable = false;
                              RecvTransportAvailable = false;
                              VideoProducerAvailable = false;
                              ScreenVideoProducerAvailable = false;

                              lock (ConsumerProducerRequestsLock)
                              {
                                        ConsumerProducerRequests.Clear();
                                        ConsumerProducerRetryCounts.Clear();
                              }

                              if (MeetingVM is not null)
                              {
                                        foreach (var memberTrack in MeetingVM.MemberTracks.ToList())
                                        {
                                                  try { await memberTrack.TrackJSObject.DisposeAsync(); }
                                                  catch (Exception exception) { AppLog.Log($"Could not dispose stale member track during transport reset: {exception.Message}"); }
                                        }
                                        MeetingVM.MemberTracks.Clear();
                              }

                              await InvokeRequestNewTransports();
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                    }
                    [JSInvokable]
                    public async Task ReConsumeParticipant(string particantid) 
                    {
                              await InvokeGetMemberProducers(particantid);
                    }
                    [JSInvokable]
                    public async Task OnTrackDisposed(string participantid, string kind, string trackid)
                    {
                              if (MeetingVM is null) return;
                              AppLog.Log($"Consumed track ended: participant={participantid}, kind={kind}, track={trackid}");

                              // Match the exact ended consumer track. A participant may have a
                              // primary and secondary audio consumer, so participant+kind alone is
                              // not a safe key.
                              var memberTrack = MeetingVM.MemberTracks.FirstOrDefault(x =>
                                        x.ParticipantId == participantid && x.Kind == kind && x.TrackId == trackid);
                              if (memberTrack is not null)
                              {
                                        MeetingVM.MemberTracks.Remove(memberTrack);
                                        lock (ConsumerProducerRequestsLock)
                                        {
                                                  ConsumerProducerRequests.Remove(memberTrack.ProducerId);
                                                  ConsumerProducerRetryCounts.Remove(memberTrack.ProducerId);
                                        }
                                        try { await memberTrack.TrackJSObject.DisposeAsync(); }
                                        catch (Exception exception) { AppLog.Log($"Could not dispose ended track reference: {exception.Message}"); }
                              }

                              OnMemberTrackDisposed?.Invoke(this, new ParticipantTrackDisposeArgs { Kind = kind, ParticipantId = participantid });
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                    }
                    [JSInvokable]
                    public async Task OnUserTrackDisposed(string kind,string trackid) 
                    {
                             var meetingparticipant= MeetingVM.MemberTracks.Where(x => x.Kind == kind && x.ParticipantId==MeetingVM.MeetingParticipant.Id).FirstOrDefault();
                              OnMemberTrackDisposed?.Invoke(this, new ParticipantTrackDisposeArgs { Kind = kind, ParticipantId = MeetingVM.MeetingParticipant.Id });
                    }
                    [JSInvokable]
                    public async Task<bool> ForwardDTLSParams(bool isreceiver, string dtlsparams)
                    {
                              var hub = connection;
                              if (MeetingVM is null || hub is null)
                              {
                                        AppLog.Log($"[WEBRTC] Cannot forward DTLS parameters (receiver={isreceiver}): meeting or SignalR connection is not initialized.");
                                        return false;
                              }

                              // Automatic reconnect can be in progress exactly when mediasoup raises
                              // its connect event. Wait briefly for it rather than throwing an exception
                              // through JSInterop and Blazor's renderer.
                              if (hub.State != HubConnectionState.Connected)
                              {
                                        var deadline = DateTime.UtcNow.AddSeconds(12);
                                        while (hub.State != HubConnectionState.Connected && DateTime.UtcNow < deadline)
                                        {
                                                  await Task.Delay(200);
                                        }
                              }

                              if (hub.State != HubConnectionState.Connected)
                              {
                                        AppLog.Log($"[WEBRTC] DTLS forwarding deferred (receiver={isreceiver}); SignalR state stayed {hub.State} after reconnect wait.");
                                        return false;
                              }

                              try
                              {
                                        await hub.InvokeAsync("ForwardDTLSParamaters", new DtlsParametersRequest
                                        {
                                                  DtlsParameters = dtlsparams,
                                                  IsReceiver = isreceiver,
                                                  MeetingId = MeetingVM.Meeting.Id,
                                                  ParticipantId = MeetingVM.MeetingParticipant.Id
                                        });
                                        return true;
                              }
                              catch (Exception exception)
                              {
                                        // JSInvokable callbacks must never leak a transient browser WebSocket /
                                        // SignalR exception into a component render or click handler.
                                        AppLog.Log($"[WEBRTC] DTLS forwarding failed (receiver={isreceiver}, state={hub.State}): {exception.GetType().Name}: {exception.Message}");
                                        return false;
                              }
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
                              if (VideoProducerAvailable == active)
                              {
                                        return;
                              }

                              VideoProducerAvailable = active;
                              OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                    }
                    [JSInvokable]
                    public Task SetScreenVideoProducerAvailability(bool active)
                    {
                              if (ScreenVideoProducerAvailable != active)
                              {
                                        ScreenVideoProducerAvailable = active;
                                        OnMeetingLoaded?.Invoke(this, EventArgs.Empty);
                              }

                              return Task.CompletedTask;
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
                              if (connection?.State == HubConnectionState.Connected)
                              {
                                        await connection.InvokeAsync("NotifyServerProducerStopped", new ProducerStoppedRequest
                                        {
                                                  MeetingId = MeetingVM!.Meeting.Id,
                                                  ParticipantId = MeetingVM.MeetingParticipant.Id,
                                                  ProducerId = producerid,
                                                  Kind = kind
                                        });
                              }
                    }
                    [JSInvokable]
                    public Task SetReceiverTransportAvailability(bool active)
                    {
                              RecvTransportAvailable = active;
                              return Task.CompletedTask;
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
