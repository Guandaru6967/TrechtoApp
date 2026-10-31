using Microsoft.JSInterop;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Interfaces;

namespace TrechtoStreamSDK.Client.Services
{ public class ParticipantStreamToggleEventArgs 
          {
                    public bool IsScreen { get; set; } = false;
                    public bool IsAudio { get; set; } = false;
                    public bool IsVideo { get; set; } = false;
          }
          public class ParticipantTrackDisposeArgs : EventArgs 
          {
                    public string ParticipantId { get; set; } = string.Empty;
                    public string Kind { get; set; } = string.Empty;
          }
          public class ParticipantTrackReadyArgs : EventArgs
          {
                    public IJSObjectReference Track { get; set; }
                    public string ParticipantId { get; set; } = string.Empty;
                    public string Kind { get; set; } = string.Empty;
                    public string ProducerId { get; set; } = string.Empty;
                    public bool IsScreen { get; set; }
          }

          // Local DTO for producer-available notifications. The shared Application DTO in
          // older deployments doesn't contain IsScreen, but the hub can safely send this extra field.
          public sealed class ProducerRegistrationFailureResponse
          {
                    public string MeetingId { get; set; } = string.Empty;
                    public string ParticipantId { get; set; } = string.Empty;
                    public string RequestId { get; set; } = string.Empty;
                    public string Error { get; set; } = string.Empty;
          }

          public sealed class ProducerAvailableEventResponse
          {
                    public string ParticipantId { get; set; } = string.Empty;
                    public string ProducerId { get; set; } = string.Empty;
                    public string Kind { get; set; } = string.Empty;
                    public bool IsScreen { get; set; }
          }
          public class RecordSessionTokenEventArgs : EventArgs
          {
                    public string Token { get; set; } = string.Empty;
          }
          public class ParticipantPresentingArgs : EventArgs 
          {
                    public string ParticipantId { get; set; }=string.Empty;
                    public bool ToggleAction { get; set; } = false;
          }
          public class ParticipantStreamArgs : EventArgs
          {
                    public IJSObjectReference Stream { get; set; }
                   
          }
          public class DeviceErrorArgs : EventArgs 
          {
                    public string ErrorMessage { get; set; } = string.Empty;
                    public string ErrorTitle { get; set; } = string.Empty;
          }
          public class ParticipantJoinedArgs : EventArgs
          {
                    public string ParticipantId { get; set; } = string.Empty;
                    public string ParticipantUserName { get; set; } = string.Empty; 
          }
          public class ParticipantLeftArgs : EventArgs
          {
                    public MeetingLeaveReason Reason { get; set; } = MeetingLeaveReason.NONE;
                    public string ParticipantId { get; set; } = string.Empty;
                    public string ParticipantUserName { get; set; } = string.Empty;
          }
          public class MemberProducerConnectionArgs : EventArgs
          {
                    public string ParticipantId { get; set; } = string.Empty;
                    public bool Active { get; set; } = false;
          }
          public partial class MeetingRoomService
          {
                    public event EventHandler OnMeetingLoaded;
                    public event EventHandler OnMeetingLeave;
                    public event EventHandler OnMeetingJoined;

                    public event EventHandler<ParticipantJoinedArgs> OnMemberJoined;
                    public event EventHandler<ParticipantLeftArgs> OnMemberLeft;

                    public event EventHandler OnMeetingDisconnected;
                    public event EventHandler OnMeetingReconnected;
                    public event EventHandler OnUserJoined;

                    public event EventHandler OnRecordingStarted;
                    public event EventHandler OnRecordingStopped;

                    public event EventHandler OnHostJoined;
                    public event EventHandler OnHostLeft;

                    public event EventHandler<ParticipantStreamToggleEventArgs> OnMemberToggleStream;

                    public event EventHandler<ParticipantTrackReadyArgs> OnMemberTrackReady;
                    public event EventHandler<ParticipantTrackReadyArgs> OnLocalScreenAudioTrackReady;
                    public event EventHandler<ParticipantTrackDisposeArgs> OnMemberTrackDisposed;

                    public event EventHandler OnAllParticipantsLoaded;
                    public event EventHandler<ParticipantStreamArgs> OnScreenStreamReady;
                    public event EventHandler<ParticipantStreamArgs> OnUserStreamReady;
                    public event EventHandler<DeviceErrorArgs> OnMediaDeviceError;
                    public event EventHandler<ParticipantPresentingArgs> OnMemberPresenting;

                    public event EventHandler<MemberProducerConnectionArgs> OnMemberProducerConnectionArgs;

                    public event EventHandler<RecordSessionTokenEventArgs> OnRecordingSessionToken;

                    public event EventHandler OnMemberTrackPause;
                    public event EventHandler OnMemberTrackResume;
                    public event EventHandler OnUserTracksConnected;
                    public event EventHandler OnMemberStreamToggle;

                    public event EventHandler OnChatMessage;

                    public event EventHandler OnDisconnected;
                    public event EventHandler OnReconnected;
                    public event EventHandler OnReconnecting;
                    // Raised after the meeting reconnect workflow has rebuilt transports and requested fresh media.
                    public event EventHandler? OnMediaSessionRestored;

          }

}
