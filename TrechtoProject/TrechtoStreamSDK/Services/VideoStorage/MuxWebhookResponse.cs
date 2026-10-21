namespace TrechtoStreamingSDK.Services.VideoStorage
{

          // Define classes to represent the structure of the Mux webhook payload
          public class MuxEvent
          {
                    public string Type { get; set; }
                    public MuxObject Object { get; set; }
                    public string Id { get; set; }
                    public MuxEnvironment Environment { get; set; }
                    public MuxData Data { get; set; }
                    public DateTime CreatedAt { get; set; }
                    // Add other properties as needed
          }
          public class MuxObject
          {
                    public string Type { get; set; }
                    public string Id { get; set; }
          }

          public class MuxData
          {
                    public string Status { get; set; }
                    public string Id { get; set; }
                    public double Duration { get; set; }
                    // Add other properties as needed
          }
          public class MuxWebHookResponse
          {
                    public string type { get; set; } = string.Empty;
                    public MuxObject _object { get; set; }
                    public string id { get; set; }=string.Empty;
                    public Environment environment { get; set; }
                    public object data { get; set; }
                    public string created_at { get; set; }
                    public object? accessor_source { get; set; }
                    public object? accessor { get; set; }
                    public object? request_id { get; set; }
          }

          public class MuxEnvironment
          {
                    public string Name { get; set; }
                    public string Id { get; set; }
          }


          public class Environment
          {
                    public string name { get; set; }=string.Empty;
                    public string id { get; set; }=string.Empty;
          }

          public class Data
          {
                    public Track[] tracks { get; set; }
                    public string status { get; set; }=string.Empty;
                    public string max_stored_resolution { get; set; }=string.Empty;
                    public float max_stored_frame_rate { get; set; }
                    public string id { get; set; }=string.Empty;
                    public float duration { get; set; }
                    public string created_at { get; set; }
                    public string aspect_ratio { get; set; }=string.Empty;
          }

          public class Track
          {
                    public string type { get; set; }=string.Empty;
                    public int max_width { get; set; }
                    public int max_height { get; set; }
                    public float max_frame_rate { get; set; }
                    public string id { get; set; }=string.Empty;
                    public float duration { get; set; }
                    public int max_channels { get; set; }
                    public string max_channel_layout { get; set; }=string.Empty;
          }

}
