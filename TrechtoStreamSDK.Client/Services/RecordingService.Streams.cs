using Microsoft.JSInterop;
using System.Text.Json;

namespace TrechtoStreamSDK.Client.Services
{
          public partial class RecordingService
          {
                    readonly Dictionary<string, Tuple<IJSObjectReference?, IJSObjectReference?>> ParticipantStreams  = new Dictionary<string, Tuple<IJSObjectReference?, IJSObjectReference?>>();

                    public async Task AddUserStreams(string userid, IJSObjectReference useraudiotrack, IJSObjectReference uservideotrack)
                    {
                              if (IsParameterized)
                              {
                                        UserId = userid;
                                        await AddPeerStream(UserId, useraudiotrack, uservideotrack);//userstream);
                              }
                    }

                    public async Task UpdateUserVideoTrack(IJSObjectReference audioTrack)
                    {
                              var userstream = ParticipantStreams.Where(x => x.Key == ViewModel.MeetingParticipant.Id).FirstOrDefault();
                              await ReplaceUserVideoTrack(audioTrack);
                              if (MemberPresenting == UserId)
                              {
                                        if (RecorderStreamMerger is not null)
                                        {
                                                  await RecorderStreamMerger.AddStreamAsync(userstream.Value.Item2);
                                        }
                              }
                    }

                    public async Task UpdateUserAudioTrack(IJSObjectReference audioTrack)
                    {
                              //UserStream = stream;
                              var userstream = ParticipantStreams.Where(x => x.Key == ViewModel.MeetingParticipant.Id).FirstOrDefault();
                              await ReplaceUserAudioTrack(audioTrack);
                              if (MemberPresenting == UserId)
                              {
                                        if (RecorderStreamMerger is not null)
                                        {
                                                  await RecorderStreamMerger.AddStreamAsync(userstream.Value.Item2);
                                        }
                              }

                    }

                    public async Task<IJSObjectReference> CreateStream(IJSObjectReference? audioTrack, IJSObjectReference? videoTrack)
                    {
                              AppLog.Log($"Tracks : {audioTrack} ,{videoTrack}");
                              return await BlazorJS.InvokeAsync<IJSObjectReference>("createMediaStream", audioTrack, videoTrack);
                    }

                    public async Task SetMemberAudioTrack(string participant,IJSObjectReference audiotrack)
                    {
                              Tuple<IJSObjectReference?, IJSObjectReference?> stream;
                              IJSObjectReference? videostream = null;
                              IJSObjectReference? audiostream = null;
                              if (ParticipantStreams.ContainsKey(participant))
                              {
                                        
                                        stream = ParticipantStreams[participant];
                                        audiostream = stream.Item1;
                                        videostream = stream.Item2;
                                        if (audiostream is not null)
                                        {
                                                  await RecorderStreamMerger!.RemoveStreamAsync(audiostream);
                                                  audiostream = await BlazorJS.InvokeAsync<IJSObjectReference>("replaceAudioTrack", audiostream, audiotrack);
                                        }
                                        else 
                                        {
                                                  audiostream = await CreateStream(audiotrack, null);
                                        }
                              }
                              else
                              {
                                        audiostream = await CreateStream(audiotrack, null);
                                       
                                        stream = new Tuple<IJSObjectReference?, IJSObjectReference?>(audiostream, null);
                                        ParticipantStreams[participant] = stream;
                              }
                       
                         
                              ParticipantStreams[participant] = new(audiostream, videostream);
                              if (stream is not null)
                              {
                                        await RecorderStreamMerger!.AddStreamAsync(audiostream);
                              }
                    }
                    public async Task SetMemberVideoTrack(string participant, IJSObjectReference track)
                    {
                              Tuple<IJSObjectReference?, IJSObjectReference?> stream;
                              IJSObjectReference? videostream = null;
                              IJSObjectReference? audiostream = null;
                              if (ParticipantStreams.ContainsKey(participant))
                              {
                                         stream = ParticipantStreams[participant];
                                         audiostream = stream.Item1;
                                         videostream = stream.Item2;
                                        if (videostream is not null)
                                        {
                                                  if (MemberPresenting == string.Empty || MemberPresenting == ViewModel.MeetingParticipant.Id)
                                                  {
                                                            await RecorderStreamMerger!.RemoveStreamAsync(videostream);
                                                  }

                                                  videostream = await BlazorJS.InvokeAsync<IJSObjectReference>("replaceVideoTrack", videostream, track);
                                        }
                                        else
                                        {
                                                  videostream = await CreateStream(track, null);
                                        }
                              }
                              else 
                              {
                                        videostream = await CreateStream(null, track);
                                        stream = new Tuple<IJSObjectReference?, IJSObjectReference?>(null, videostream);
                                        ParticipantStreams[participant] = stream;
                              }
                              
                          
                             
                              ParticipantStreams[participant] = new(audiostream, videostream);
                              if (MemberPresenting == participant || MemberPresenting == string.Empty)
                              {
                                        if (stream is not null)
                                        {
                                                  await RecorderStreamMerger!.AddStreamAsync(videostream);
                                        }
                              }
                    }

                    public async Task ReplaceUserAudioTrack(IJSObjectReference track)
                    {

                              var stream = ParticipantStreams[ViewModel.MeetingParticipant.Id];
                              var audiostream = stream.Item1;
                              if (audiostream is not null)
                              {
                                        await RecorderStreamMerger!.RemoveStreamAsync(audiostream);

                                        audiostream = await BlazorJS.InvokeAsync<IJSObjectReference>("replaceAudioTrack", audiostream, track);
                              }
                              else 
                              {
                                        audiostream= await CreateStream(track, null);
                              }
                              ParticipantStreams[ViewModel.MeetingParticipant.Id] = new(audiostream, stream.Item2);
                              if (stream is not null)
                              {
                                        await RecorderStreamMerger!.AddStreamAsync(audiostream);
                              }
                    }
                    public async Task ReplaceUserVideoTrack(IJSObjectReference track)
                    {
                              var stream = ParticipantStreams[ViewModel.MeetingParticipant.Id];
                              var videostream = stream.Item2;
                              if (videostream is not null)
                              {
                                        await RecorderStreamMerger!.RemoveStreamAsync(videostream);
                                        videostream = await BlazorJS.InvokeAsync<IJSObjectReference>("replaceVideoTrack", stream, track);
                              }
                              else 
                              {
                                        videostream=await CreateStream(null,track);
                              }
                              ParticipantStreams[ViewModel.MeetingParticipant.Id] = new(videostream, stream.Item2);
                              if (stream is not null)
                              {
                                        await RecorderStreamMerger!.AddStreamAsync(videostream);
                              }
                    }
                    

                    public async Task AddPeerStream(string peerid, IJSObjectReference audioTrack, IJSObjectReference videoTrack)
                    {
                              var audiostream = await CreateStream(audioTrack, null);
                             
                              var videostream = await CreateStream(null, videoTrack);

                              //AppLog.Log($"AddPeerStream () {peerid}  stream  {JsonSerializer.Serialize(stream)} ");
                              //var peerstream = new PeerRecordStream(peerid, new MediaStream(stream.GetAudioTracks()), new MediaStream(stream.GetVideoTracks()));
                              AppLog.Log($"Peer {peerid} ,Audio stream : {audiostream} , Video stream :{videostream}");
                              ParticipantStreams.Add(peerid, new Tuple<IJSObjectReference?, IJSObjectReference?>(audiostream,videoTrack is not null?videostream:null));
                              if (this.RecorderStreamMerger is not null)
                              {
                                        await  RecorderStreamMerger.AddStreamAsync(audiostream);
                              }
                    }
                    
                    private async Task ClearStreams()
                    {
                              foreach (var userid in ParticipantStreams.Select(x => x.Key).ToList())
                              {
                                        await RemovePeerStream(userid);

                              }
                    }
                    private async Task ClearStreamExceptUser()
                    {

                              foreach (var userid in ParticipantStreams.Where(x => x.Key != UserId).Select(x => x.Key).ToList())
                              {
                                        await RemovePeerStream(userid);

                              }
                    }

                    public async Task RemovePeerStream(string peerid)
                    {
                              var peers = ParticipantStreams.Where(x => x.Key == peerid).ToList();
                              if (peers is not null)
                              {
                                        foreach (var peer in peers)
                                        {
                                                  ParticipantStreams.Remove(peer.Key);
                                                  if (this.RecorderStreamMerger is not null)
                                                  {
                                                            if (peer.Value.Item2 is not null)
                                                            {
                                                                      await this.RecorderStreamMerger.RemoveStreamAsync(peer.Value.Item2);
                                                                      await peer.Value.Item2.DisposeAsync();
                                                            }
                                                            if (peerid == MemberPresenting)
                                                            {
                                                                      await PresentUserStream();
                                                            }
                                                  }
                                        }
                              }

                    }

                    public async Task<IJSObjectReference> GetRecordingStream()
                    {
                              return await RecorderStreamMerger!.GetResultAsync();
                    }
                    public bool RequestingMemberStream { get; set; } = false;
                    public string RequestedMemebrStreamId { get; set; } = string.Empty;

                    public async Task PresentPeerStream(string peerid)
                    {
                              try
                              {
                                        if (IS_STREAM_STARTED == false)
                                        {
                                                  return;
                                        }
                                        if (MediaRecorderService!.IsRecording == false)
                                        {
                                                  return;
                                        }
                                        RequestingMemberStream = true;
                                        RequestedMemebrStreamId = peerid;

                                        if (RecorderStreamMerger is null) { return; }
                                        //JsonSerializer.Serialize($"ParticipantStreams : {JsonSerializer.Serialize(ParticipantStreams)}");
                                        KeyValuePair<string, Tuple<IJSObjectReference?, IJSObjectReference?>>? peerstream = ParticipantStreams.Where(x => x.Key == peerid).FirstOrDefault();

                                        if (peerstream is null || peerstream.HasValue == false)
                                        {
                                                  return;
                                        }
                                        KeyValuePair<string, Tuple<IJSObjectReference?, IJSObjectReference?>>? memberpresenting = ParticipantStreams.Where(x => x.Key == MemberPresenting).FirstOrDefault();
                                        // AppLog.Log(JsonSerializer.Serialize(peerstream));
                                        if (ParticipantStreams.Where(x => x.Key == peerid).Any() == false)
                                        {

                                                  return;
                                        }
                                        if (memberpresenting is not null)
                                        {

                                                  if (memberpresenting.Value.Value.Item2 is not null)
                                                  {
                                                            await RecorderStreamMerger.RemoveStreamAsync(memberpresenting.Value.Value.Item2);
                                                  }
                                        }
                                        if (peerstream.Value.Value.Item2 is not null)
                                        {
                                                  await RecorderStreamMerger.AddStreamAsync(peerstream.Value.Value.Item2);
                                                  MemberPresenting = peerid;
                                                  RequestingMemberStream = false;
                                                  RequestedMemebrStreamId = string.Empty;
                                        }
                              }
                              catch { }
                    }

                    public async Task PresentPeerStream(string peerid, int width, int height)
                    {
                              if (this.RecorderStreamMerger is null) { return; }
                              var peerstream = ParticipantStreams.Where(x => x.Key == peerid).FirstOrDefault();

                              var memberpresenting = ParticipantStreams.Where(x => x.Key == MemberPresenting).FirstOrDefault();
                              if (memberpresenting.Value.Item2 is not null)
                              {
                                        await this.RecorderStreamMerger.RemoveStreamAsync(memberpresenting.Value.Item2);
                              }
                              if (peerstream.Value is not null)
                              {
                                        AppLog.Log($"Setting Video stream merger for peer {peerid} to width and height {width}x{height}");
                                        if (width != 0 && height != 0)
                                        {
                                                  await this.RecorderStreamMerger.SetOutputSizeAsync(width, height);
                                        }
                                        if (peerstream.Value.Item2 is not null)
                                        {
                                                  await this.RecorderStreamMerger.AddStreamAsync(peerstream.Value.Item2);
                                        }
                                        MemberPresenting = peerid;
                              }
                    }

                    public async Task PresentUserStream()
                    {
                              if (RecorderStreamMerger is null)
                              {
                                        return;
                              }
                              if (MemberPresenting != UserId)
                              {
                                        var members = ParticipantStreams.Where(x => x.Key == MemberPresenting).ToList();
                                        if (members.Count > 0)
                                        {
                                                  var member = members.FirstOrDefault();
                                                  if (member.Value.Item2 is not null)
                                                  {
                                                            await RecorderStreamMerger.RemoveStreamAsync(member.Value.Item2);
                                                  }

                                        }

                              }

                              var userstream = ParticipantStreams.Where(x => x.Key == UserId).FirstOrDefault();

                              if (userstream.Key is not null && userstream.Value.Item2 is not null)
                              {
                                        await this.RecorderStreamMerger.AddStreamAsync(userstream.Value.Item2);
                                        MemberPresenting = UserId;
                              }


                    }

          }
}
