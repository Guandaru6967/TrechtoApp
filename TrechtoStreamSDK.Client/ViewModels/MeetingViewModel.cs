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
          }
          public class MeetingViewModel
          {
                    public List<MemberTracks> MemberTracks { get; set; } = new List<MemberTracks>();
                    public MeetingEntity Meeting { get; set; } = new MeetingEntity();
                    public MeetingParticipantEntity MeetingParticipant { get; set; } = new MeetingParticipantEntity();
                    public List<ParticipantModel> Participants { get; set; } = new List<ParticipantModel>();
                    public List<MeetingParticipantEntity> JoinedParticipants { get; set; }=new List<MeetingParticipantEntity>();
                    public bool IsWaitingRoom { get; set; } = true;
                    public bool IsJoining { get; set; } = false;
                    public bool IsLoading { get; set; } = false;
                    public string AudioDeviceId { get; set; } = string.Empty;
                    public string VideoDeviceId { get; set; } = string.Empty;


          }
}
