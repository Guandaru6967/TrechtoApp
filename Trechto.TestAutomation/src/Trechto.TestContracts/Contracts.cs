namespace Trechto.TestContracts;

public class AgentRegistration
{
    public string DeviceId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DefaultRole { get; set; } = "member";
    public string InstanceMode { get; set; } = "Member"; // Host or Member, selected on the physical device.
    public string ParticipantId { get; set; } = "";
    public string DefaultMeetingId { get; set; } = "";
    public string DefaultMeetingUrl { get; set; } = "";
    public string HostName { get; set; } = Environment.MachineName;
    public string OperatingSystem { get; set; } = "";
    public string AgentVersion { get; set; } = "1.0.0";
}

public sealed class AgentInfo : AgentRegistration
{
    public string ConnectionId { get; set; } = "";
    public bool Connected { get; set; }
    public DateTimeOffset ConnectedAtUtc { get; set; }
    public DateTimeOffset LastSeenUtc { get; set; }
}

public sealed class BrowserStep
{
    public string Action { get; set; } = "page-state";
    public string Description { get; set; } = "";
    public string Selector { get; set; } = "";
    public string Value { get; set; } = "";
    public string Url { get; set; } = "";
    public string Key { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 20;
    public int WaitSeconds { get; set; }
    public bool ContinueOnFailure { get; set; }
    public string Expected { get; set; } = "";
    public string MatchMode { get; set; } = "contains";
    public string WifiAdapterName { get; set; } = "";
}

public sealed class AgentCommand
{
    public string CommandId { get; set; } = Guid.NewGuid().ToString("N");
    public string DeviceId { get; set; } = "";
    public string ScenarioId { get; set; } = "";
    public string MeetingId { get; set; } = "";
    public string ParticipantName { get; set; } = "";
    public string ParticipantId { get; set; } = "";
    public string Role { get; set; } = "";
    public List<BrowserStep> Steps { get; set; } = [];
    public int TimeoutSeconds { get; set; } = 900;
}

public sealed class StepExecutionResult
{
    public int StepNumber { get; set; }
    public string Action { get; set; } = "";
    public string Description { get; set; } = "";
    public string Selector { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public bool Success { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset CompletedAtUtc { get; set; }
    public string ErrorMessage { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string PageTitle { get; set; } = "";
    public string Diagnostics { get; set; } = "";
    public string ArtifactFileName { get; set; } = "";
    public string ScreenshotBase64 { get; set; } = "";
}

public sealed class AgentCommandResult
{
    public string CommandId { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string ScenarioId { get; set; } = "";
    public string MeetingId { get; set; } = "";
    public bool Success { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset CompletedAtUtc { get; set; }
    public string ErrorMessage { get; set; } = "";
    public List<StepExecutionResult> Steps { get; set; } = [];
}

public sealed class DeviceAssignment
{
    public string DeviceId { get; set; } = "";
    public string Role { get; set; } = "student";
    public string ParticipantName { get; set; } = "";
    public string ParticipantId { get; set; } = "";
}

public sealed class ScenarioRunRequest
{
    public string ScenarioId { get; set; } = "";
    public string MeetingId { get; set; } = "";
    public string MeetingUrl { get; set; } = "";
    public string RecordingUrl { get; set; } = "";
    public List<DeviceAssignment> Assignments { get; set; } = [];
    public Dictionary<string, string> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ScenarioCatalog
{
    public List<ScenarioDefinition> Scenarios { get; set; } = [];
}

public sealed class ScenarioDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> RequiredRoles { get; set; } = [];
    public List<string> Limitations { get; set; } = [];
    public List<ScenarioPhase> Phases { get; set; } = [];
}

public sealed class ScenarioPhase
{
    public string Name { get; set; } = "";
    public int DelayAfterSeconds { get; set; }
    public Dictionary<string, List<BrowserStep>> RoleSteps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class TestRunReport
{
    public string RunId { get; set; } = Guid.NewGuid().ToString("N");
    public string ScenarioId { get; set; } = "";
    public string ScenarioName { get; set; } = "";
    public string ScenarioDescription { get; set; } = "";
    public string MeetingId { get; set; } = "";
    public string MeetingUrl { get; set; } = "";
    public string RecordingUrl { get; set; } = "";
    public string Status { get; set; } = "Queued";
    public string RecordingStatus { get; set; } = "NOT VERIFIED";
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public List<ReportParticipant> Participants { get; set; } = [];
    public List<TestStepReport> Steps { get; set; } = [];
    public List<string> Issues { get; set; } = [];
    public string ReportDirectory { get; set; } = "";
    public List<string> Limitations { get; set; } = [];
    public Dictionary<string, string> RunVariables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ReportParticipant
{
    public string DeviceId { get; set; } = "";
    public string ParticipantName { get; set; } = "";
    public string ParticipantId { get; set; } = "";
    public string RecordingStatus { get; set; } = "NOT VERIFIED";
    public string Role { get; set; } = "";
    public string InstanceMode { get; set; } = "Member";
    public string HostName { get; set; } = "";
    public string OperatingSystem { get; set; } = "";
}

public sealed class TestStepReport
{
    public int Number { get; set; }
    public string Phase { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string ParticipantName { get; set; } = "";
    public string ParticipantId { get; set; } = "";
    public string Role { get; set; } = "";
    public string InstanceMode { get; set; } = "Member";
    public string Action { get; set; } = "";
    public string ControlOrSelector { get; set; } = "";
    public string Description { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public string Status { get; set; } = "NotRun";
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset CompletedAtUtc { get; set; }
    public string ErrorMessage { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string PageTitle { get; set; } = "";
    public string Diagnostics { get; set; } = "";
    public string ScreenshotPath { get; set; } = "";
}

public sealed class ManualCommandRequest
{
    public string ScenarioId { get; set; } = "manual";
    public string MeetingId { get; set; } = "";
    public string ParticipantName { get; set; } = "";
    public string ParticipantId { get; set; } = "";
    public string Role { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 180;
    public List<BrowserStep> Steps { get; set; } = [];
}
