namespace TrechtoStreamSDK.Models
{
          public class Meeting
          {
                    public string Title { get; set; }=string.Empty;
                    public string Description { get; set; }=string.Empty;
                    public DateTimeOffset StartTime { get; set; } = DateTimeOffset.MinValue;
                    public DateTimeOffset CreationTime { get; set; }=DateTimeOffset.MinValue;
                    public DateTimeOffset EndTime { get; set; } = DateTimeOffset.MinValue;
                    public string HostId { get; set; } = string.Empty;
                    public List<Participant> Participants { get; set; } = new List<Participant>();
          }
}
