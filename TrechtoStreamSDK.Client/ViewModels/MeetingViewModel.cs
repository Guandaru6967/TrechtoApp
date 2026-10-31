using Microsoft.JSInterop;
using StreamingSDK.Domain.Entities;
using TrechtoStreamSDK.Client.Services;

namespace TrechtoStreamSDK.Client.ViewModels
{
          public class MemberTracks
          {
                    public string ProducerId { get; set; } = string.Empty;
                    public string ParticipantId { get; set; } = string.Empty;
                    public string Kind { get; set; } = string.Empty;
                    public string TrackId { get; set; } = string.Empty;
                    public bool IsScreen { get; set; }
                    public IJSObjectReference TrackJSObject { get; set; } = default!;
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
                    //Flag is true when requesting producers for a participant in the meeting.
                    public bool OnMemberProducerRequest { get; set; } = false;
                    public string ParticipantIdProducerRequested { get; set; } = string.Empty;
                    public List<MemberTracks> MemberTracks { get; set; } = new List<MemberTracks>();
                    public MeetingEntity Meeting { get; set; } = new MeetingEntity();
                    public MeetingParticipantEntity MeetingParticipant { get; set; } = new MeetingParticipantEntity();
                    public List<ParticipantModel> Participants { get; set; } = new List<ParticipantModel>();
                    public List<MeetingParticipantEntity> JoinedParticipants { get; set; }=new List<MeetingParticipantEntity>();
                    public bool IsChatActive { get; set; } = false;
                    public bool HasNewMessage { get; set; } = false;
                    public MeetingSettings MeetingSettings { get; set; } = new MeetingSettings();

                    public MemberProducerStates UserProducerState{ get; set; } =new MemberProducerStates();
                    public string TextMessage { get; set; } = string.Empty;
                    public bool IsWaitingRoom { get; set; } = true;
                    public bool IsJoining { get; set; } = false;
                    public bool IsHostWaiting { get; set; } = false;
                    public bool IsLoading { get; set; } = false;
                    public string AudioDeviceId { get; set; } = string.Empty;
                    public string VideoDeviceId { get; set; } = string.Empty;

                    public bool IsStudentMode { get; set; } = false;
                    public bool IsRecording { get; set; } = false;

                    public string? LoadingText { get => IsJoining ? "Joining Meeting .. " : IsLoading ? "Meeting is loading..." : IsStudentMode ? "Waiting for meeting host to join the meeting." : Meeting?.Title; }
                    public string? SecondaryText { get => IsJoining || IsLoading ? Meeting.Title:IsStudentMode ? "Please stand by while we wait for them to join." : Meeting?.Title; }


          }
}
