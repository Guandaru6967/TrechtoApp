using Microsoft.JSInterop;

namespace TrechtoStreamSDK.Client.Services
{
          public class ParticipantStreamToggleEventArgs 
          {
                    public bool IsScreen { get; set; } = false;
                    public bool IsAudio { get; set; } = false;
                    public bool IsVideo { get; set; } = false;
          }
          public class ParticipantTrackReadyArgs :EventArgs
          {
                    public IJSObjectReference Track { get; set; }
                    public string ParticipantId { get; set; } = string.Empty;
          }
          public class ParticipantStreamArgs : EventArgs
          {
                    public IJSObjectReference Stream { get; set; }
                   
          }
          public partial class MeetingRoomService
          {
                    public event EventHandler OnMeetingLoaded;
                    public event EventHandler OnMeetingLeave;
                    public event EventHandler OnMeetingJoined;

                    public event EventHandler OnMemberJoined;
                    public event EventHandler OnMemberLeft;

                    public event EventHandler OnMeetingDisconnected;
                    public event EventHandler OnMeetingReconnected;
                    public event EventHandler OnUserJoined;

                    public event EventHandler OnRecordingStarted;
                    public event EventHandler OnRecordingStopped;

                    public event EventHandler OnHostJoined;
                    public event EventHandler OnHostLeft;

                    public event EventHandler<ParticipantStreamToggleEventArgs> OnMemberToggleStream;

                    public event EventHandler<ParticipantTrackReadyArgs> OnMemberTrackReady;

                    public event EventHandler OnAllParticipantsLoaded;
                    public event EventHandler<ParticipantStreamArgs> OnScreenStreamReady;
                    public event EventHandler<ParticipantStreamArgs> OnUserStreamReady;

          }
}
