using Microsoft.JSInterop;
using StreamingSDK.Domain.Entities;
using TrechtoStreamSDK.Client.Services;

namespace TrechtoStreamSDK.Client.ViewModels
{
          public class MemberTracks
          {
                    public string ProducerId { get; set; }
                    public string ParticipantId { get; set; }
                    public string Kind { get; set; } = string.Empty;
                    public IJSObjectReference TrackJSObject { get; set; }
                    public int Width { get; set; } = 0;
                    public int Height { get; set; } = 0;
          }
          public class MemberProducerStates 
          {
                    public string SecondaryAudioProducerId { get; set; }= string.Empty;
                    public bool IsAudioInitiated { get; set; } = false;
                    public bool IsVideoInitiated { get; set; } = false;
                    public bool IsSecondaryAudioInitiated { get; set; } = false;
                    public bool IsVideoConnected { get; set; } = false;
                    public bool IsSecondaryAudioConnected { get; set; } = false;
                    public bool IsAudioConnected { get; set; } = false;
                    public string VideoProducerId { get; set; }=string.Empty;
                    public string AudioProducerId { get; set; }       =string.Empty;
          }
          public class MeetingViewModel
          {
                    public List<MemberTracks> MemberTracks { get; set; } = new List<MemberTracks>();
                    public MeetingEntity Meeting { get; set; } = new MeetingEntity();
                    public MeetingParticipantEntity MeetingParticipant { get; set; } = new MeetingParticipantEntity();
                    public List<ParticipantModel> Participants { get; set; } = new List<ParticipantModel>();
                    public List<MeetingParticipantEntity> JoinedParticipants { get; set; }=new List<MeetingParticipantEntity>();

                    public MemberProducerStates UserProducerState{ get; set; } =new MemberProducerStates();

                    public bool IsWaitingRoom { get; set; } = true;
                    public bool IsJoining { get; set; } = false;
                    public bool IsLoading { get; set; } = false;
                    public string AudioDeviceId { get; set; } = string.Empty;
                    public string VideoDeviceId { get; set; } = string.Empty;


          }
}
