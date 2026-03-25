using StreamingSDK.Domain.Entities;

namespace TrechtoStreamSDK.Client.ViewModels
{
          public class MeetingViewModel
          {
                    public MeetingEntity Meeting { get; set; } = new MeetingEntity();
                    public MeetingParticipantEntity MeetingParticipant { get; set; } = new MeetingParticipantEntity();
                    public List<MeetingParticipantEntity> JoinedParticipants { get; set; }=new List<MeetingParticipantEntity>();
                    public bool IsWaitingRoom { get; set; } = true;
                    public bool IsJoining { get; set; } = false;
                    public bool IsLoading { get; set; } = false;
                    public string AudioDeviceId { get; set; } = string.Empty;
                    public string VideoDeviceId { get; set; } = string.Empty;


          }
}
