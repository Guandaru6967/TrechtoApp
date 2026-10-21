using System.Text.Json;

namespace Trechto.TestAgent;

public sealed class AgentOptions
{
    public AgentConnectionOptions Agent { get; set; } = new();
    public BrowserOptions Browser { get; set; } = new();

    public static AgentOptions Load(string[] args)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path)) path = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
        var options = File.Exists(path)
            ? JsonSerializer.Deserialize<AgentOptions>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new AgentOptions()
            : new AgentOptions();
        for (var i = 0; i < args.Length; i++)
        {
            string Value() => i + 1 < args.Length ? args[++i] : "";
            switch (args[i].ToLowerInvariant())
            {
                case "--controller": options.Agent.ControllerUrl = Value(); break;
                case "--token": options.Agent.AgentToken = Value(); break;
                case "--device-id": options.Agent.DeviceId = Value(); break;
                case "--name": options.Agent.DisplayName = Value(); break;
                case "--role": options.Agent.DefaultRole = Value(); break;
                case "--participant-id": options.Agent.ParticipantId = Value(); break;
                case "--meeting-id": options.Agent.DefaultMeetingId = Value(); break;
                case "--meeting-url": options.Agent.DefaultMeetingUrl = Value(); break;
                case "--storage-state": options.Browser.StorageStatePath = Value(); break;
                case "--headless": options.Browser.Headless = Value().Equals("true", StringComparison.OrdinalIgnoreCase); break;
            }
        }
        options.Agent.DeviceId = Environment.GetEnvironmentVariable("TRECHTO_TEST_DEVICE_ID") ?? options.Agent.DeviceId;
        options.Agent.AgentToken = Environment.GetEnvironmentVariable("TRECHTO_TEST_AGENT_TOKEN") ?? options.Agent.AgentToken;
        options.Agent.ControllerUrl = Environment.GetEnvironmentVariable("TRECHTO_TEST_CONTROLLER_URL") ?? options.Agent.ControllerUrl;
        options.Agent.DefaultMeetingId = Environment.GetEnvironmentVariable("TRECHTO_TEST_MEETING_ID") ?? options.Agent.DefaultMeetingId;
        options.Agent.DefaultMeetingUrl = Environment.GetEnvironmentVariable("TRECHTO_TEST_MEETING_URL") ?? options.Agent.DefaultMeetingUrl;
        options.Browser.StorageStatePath = Environment.GetEnvironmentVariable("TRECHTO_TEST_STORAGE_STATE_PATH") ?? options.Browser.StorageStatePath;
        options.Browser.AllowWifiInterruption = string.Equals(Environment.GetEnvironmentVariable("TRECHTO_TEST_ALLOW_WIFI_CYCLE"), "true", StringComparison.OrdinalIgnoreCase) || options.Browser.AllowWifiInterruption;
        return options;
    }
}

public sealed class AgentConnectionOptions
{
    public string ControllerUrl { get; set; } = "http://127.0.0.1:5088";
    public string AgentToken { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DefaultRole { get; set; } = "ask";
    public string ParticipantId { get; set; } = "";
    public string DefaultMeetingId { get; set; } = "";
    public string DefaultMeetingUrl { get; set; } = "";
    public int ReconnectReportSeconds { get; set; } = 180;
}

public sealed class BrowserOptions
{
    public string Channel { get; set; } = "msedge";
    public bool Headless { get; set; }
    public bool GrantCameraMicrophonePermission { get; set; } = true;
    public bool UseFakeMediaDevices { get; set; }
    public bool AutoSelectScreenShareSource { get; set; } = true;
    public bool AllowWifiInterruption { get; set; }
    public string WifiAdapterName { get; set; } = "Wi-Fi";
    public string InternetProbeUrl { get; set; } = "https://www.msftconnecttest.com/connecttest.txt";
    public string ArtifactsDirectory { get; set; } = "agent-artifacts";
    public string StorageStatePath { get; set; } = "";
}
