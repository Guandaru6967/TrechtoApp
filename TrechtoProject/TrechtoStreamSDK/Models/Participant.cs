namespace TrechtoStreamSDK.Models
{
          public class Participant
          {
                    public DateTimeOffset JoinTime { get; set; }
                    public string Name { get; set; }
                    public string Id { get; set; }
                    public string Role { get; set; }
                    public bool AudioState { get; set; }
                    public bool VideoState { get; set; }
                    public bool ScreenSharingState { get; set; }
                    public DateTimeOffset LeaveTime { get; set; }
                    public bool IsHost { get; set; } = false;
          }
}
