using Trechto.TestContracts;

namespace Trechto.TestController.Services;

public sealed class ScenarioCoordinator(ScenarioCatalogService catalog, AgentRegistry registry, ReportStore reports, ILogger<ScenarioCoordinator> logger)
{
    private readonly object _reservationLock = new();
    private readonly Dictionary<string, string> _activeDevices = new(StringComparer.OrdinalIgnoreCase);

    public async Task<TestRunReport> StartAsync(ScenarioRunRequest request)
    {
        request.Variables ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var definition = catalog.Get(request.ScenarioId);
        var registeredAgents = registry.GetAll();
        foreach (var assignment in request.Assignments)
        {
            if (string.IsNullOrWhiteSpace(assignment.ParticipantId))
            {
                var agent = registeredAgents.FirstOrDefault(x => string.Equals(x.DeviceId, assignment.DeviceId, StringComparison.OrdinalIgnoreCase));
                assignment.ParticipantId = agent?.ParticipantId ?? "";
                if (string.IsNullOrWhiteSpace(assignment.ParticipantId) && !IsHostRole(assignment.Role))
                    assignment.ParticipantId = Guid.NewGuid().ToString("N");
            }
        }
        var report = new TestRunReport
        {
            RunId = Guid.NewGuid().ToString("N"),
            ScenarioId = definition.Id,
            ScenarioName = definition.Name,
            ScenarioDescription = definition.Description,
            MeetingId = request.MeetingId,
            MeetingUrl = request.MeetingUrl,
            RecordingUrl = ResolveRecordingUrl(request),
            RunVariables = request.Variables.Where(pair =>
                    !pair.Key.Contains("token", StringComparison.OrdinalIgnoreCase) &&
                    !pair.Key.Contains("password", StringComparison.OrdinalIgnoreCase) &&
                    !pair.Key.Contains("secret", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase),
            Limitations = definition.Limitations,
            Status = "Running",
            StartedAtUtc = DateTimeOffset.UtcNow,
            Participants = request.Assignments.Select(a =>
            {
                var agent = registry.GetAll().FirstOrDefault(x => string.Equals(x.DeviceId, a.DeviceId, StringComparison.OrdinalIgnoreCase));
                return new ReportParticipant { DeviceId = a.DeviceId, ParticipantName = string.IsNullOrWhiteSpace(a.ParticipantName) ? a.DeviceId : a.ParticipantName, ParticipantId = string.IsNullOrWhiteSpace(a.ParticipantId) ? agent?.ParticipantId ?? "" : a.ParticipantId, Role = a.Role, InstanceMode = agent?.InstanceMode ?? "Unknown / offline", HostName = agent?.HostName ?? "Unknown / offline", OperatingSystem = agent?.OperatingSystem ?? "Unknown / offline" };
            }).ToList()
        };
        var assignedRoles = request.Assignments.Select(a => a.Role).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missingRoles = definition.RequiredRoles.Where(r => !assignedRoles.Contains(r)).ToArray();
        if (missingRoles.Length > 0) report.Issues.Add("Scenario required role(s) not assigned: " + string.Join(", ", missingRoles) + ". This report will be FAIL because those participants were not covered.");
        var hostsWithoutId = request.Assignments.Where(a => IsHostRole(a.Role) && string.IsNullOrWhiteSpace(a.ParticipantId)).Select(a => a.DeviceId).ToArray();
        if (hostsWithoutId.Length > 0) report.Issues.Add("Trainer/host participant ID is required for device(s): " + string.Join(", ", hostsWithoutId) + ".");

        var duplicateDevices = request.Assignments.GroupBy(a => a.DeviceId, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
        if (duplicateDevices.Length > 0) report.Issues.Add("The same physical agent was assigned more than once: " + string.Join(", ", duplicateDevices) + ". Use distinct device IDs for simultaneous participants.");

        foreach (var assignment in request.Assignments)
        {
            var agent = registeredAgents.FirstOrDefault(x => string.Equals(x.DeviceId, assignment.DeviceId, StringComparison.OrdinalIgnoreCase));
            if (agent is null || !agent.Connected) continue;
            var requestedMode = GetRoleMode(assignment.Role);
            var actualMode = GetInstanceMode(agent);
            if (!string.Equals(requestedMode, actualMode, StringComparison.OrdinalIgnoreCase))
                report.Issues.Add($"Role/mode mismatch for device '{assignment.DeviceId}': this instance was started in {actualMode} mode, but scenario role '{assignment.Role}' requires {requestedMode} mode. Restart that agent and select the correct Host/Member mode.");
        }

        var offline = request.Assignments.Where(a => !registeredAgents.Any(x => x.Connected && string.Equals(x.DeviceId, a.DeviceId, StringComparison.OrdinalIgnoreCase))).Select(a => a.DeviceId).ToArray();
        if (offline.Length > 0) report.Issues.Add("One or more assigned devices were offline when the run was created: " + string.Join(", ", offline));
        if (report.Issues.Count > 0)
        {
            var now = DateTimeOffset.UtcNow;
            report.Status = "FAIL";
            report.CompletedAtUtc = now;
            report.Steps.Add(new TestStepReport
            {
                Number = 1,
                Phase = "Preflight",
                Action = "validate-assignments",
                InstanceMode = "Controller / preflight",
                ControlOrSelector = "Scenario role assignments / agent registrations",
                Description = "Validate device availability and selected Host/Member modes before touching the meeting UI.",
                Expected = "Every required role is assigned to an online, uniquely assigned agent whose chosen mode matches the scenario role.",
                Actual = string.Join(Environment.NewLine, report.Issues),
                Status = "FAIL",
                StartedAtUtc = now,
                CompletedAtUtc = now,
                ErrorMessage = "Preflight validation failed. The meeting scenario was not dispatched to devices."
            });
            await reports.AddAsync(report);
            return report;
        }

        lock (_reservationLock)
        {
            var busy = request.Assignments
                .Where(assignment => _activeDevices.ContainsKey(assignment.DeviceId))
                .Select(assignment => $"{assignment.DeviceId} (run {_activeDevices[assignment.DeviceId]})")
                .ToArray();
            if (busy.Length > 0)
            {
                report.Issues.Add("An agent is already participating in another active meeting run: " + string.Join(", ", busy));
                report.Status = "FAIL";
                report.CompletedAtUtc = DateTimeOffset.UtcNow;
                report.Steps.Add(new TestStepReport
                {
                    Number = 1,
                    Phase = "Preflight",
                    Action = "reserve-agents",
                    Description = "Ensure each physical agent is assigned to only one active meeting run at a time.",
                    Expected = "Every selected agent is available for this run.",
                    Actual = string.Join(Environment.NewLine, report.Issues),
                    Status = "FAIL",
                    StartedAtUtc = report.StartedAtUtc,
                    CompletedAtUtc = report.CompletedAtUtc.Value,
                    ErrorMessage = "One or more selected agents are reserved by an active run."
                });
            }
            else
            {
                foreach (var assignment in request.Assignments) _activeDevices[assignment.DeviceId] = report.RunId;
            }
        }
        if (report.Status == "FAIL")
        {
            await reports.AddAsync(report);
            return report;
        }

        try
        {
            await reports.AddAsync(report);
            _ = Task.Run(() => RunScenarioAsync(definition, request, report));
        }
        catch
        {
            ReleaseAgents(report.RunId, request.Assignments);
            throw;
        }
        return report;
    }

    private async Task RunScenarioAsync(ScenarioDefinition definition, ScenarioRunRequest request, TestRunReport report)
    {
        try
        {
            var variables = new Dictionary<string, string>(request.Variables, StringComparer.OrdinalIgnoreCase)
            {
                ["meetingUrl"] = request.MeetingUrl,
                ["meetingId"] = request.MeetingId,
                ["recordingUrl"] = report.RecordingUrl,
                ["runId"] = report.RunId,
                ["testMarker"] = "TST-" + report.RunId[..8].ToUpperInvariant(),
                ["studentChatMarker"] = "TST-STUDENT-" + report.RunId[..8].ToUpperInvariant(),
                ["hostChatMarker"] = "TST-HOST-" + report.RunId[..8].ToUpperInvariant()
            };

            foreach (var phase in definition.Phases)
            {
                var tasks = new List<Task>();
                foreach (var assignment in request.Assignments)
                {
                    var steps = ResolveSteps(phase, assignment.Role);
                    if (steps.Count == 0) continue;
                    var personalized = steps.Select(s => Expand(s, variables, assignment)).ToList();
                    tasks.Add(ExecuteForDeviceAsync(report, phase.Name, assignment, personalized));
                }
                await Task.WhenAll(tasks);
                await reports.SaveAsync(report);
                if (phase.DelayAfterSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(phase.DelayAfterSeconds));
            }

            await VerifyStudentRecordingAsync(report, request);
            lock (report)
            {
                var fails = report.Steps.Any(s => s.Status == "FAIL") || report.Issues.Count > 0;
                report.Status = fails ? "FAIL" : (report.Limitations.Count > 0 ? "PARTIAL" : "PASS");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scenario {ScenarioId} run {RunId} failed", definition.Id, report.RunId);
            lock (report)
            {
                report.Issues.Add("Scenario runner error: " + ex.Message);
                report.Status = "FAIL";
            }
        }
        finally
        {
            lock (report) report.CompletedAtUtc = DateTimeOffset.UtcNow;
            try { await reports.SaveAsync(report); }
            finally { ReleaseAgents(report.RunId, request.Assignments); }
        }
    }

    private void ReleaseAgents(string runId, IEnumerable<DeviceAssignment> assignments)
    {
        lock (_reservationLock)
        {
            foreach (var assignment in assignments)
            {
                if (_activeDevices.TryGetValue(assignment.DeviceId, out var reservedRun) && reservedRun == runId)
                    _activeDevices.Remove(assignment.DeviceId);
            }
        }
    }

    private async Task ExecuteForDeviceAsync(TestRunReport report, string phaseName, DeviceAssignment assignment, List<BrowserStep> steps)
    {
        var command = new AgentCommand
        {
            DeviceId = assignment.DeviceId,
            ScenarioId = report.ScenarioId,
            MeetingId = report.MeetingId,
            ParticipantName = string.IsNullOrWhiteSpace(assignment.ParticipantName) ? assignment.DeviceId : assignment.ParticipantName,
            ParticipantId = assignment.ParticipantId,
            Role = assignment.Role,
            TimeoutSeconds = Math.Clamp(steps.Sum(s => Math.Max(5, s.TimeoutSeconds)) + steps.Sum(s => s.WaitSeconds) + 60, 60, 1800),
            Steps = steps
        };
        var result = await registry.DispatchAsync(command, CancellationToken.None);
        if (!result.Success && result.Steps.Count == 0)
        {
            lock (report)
            {
                report.Steps.Add(new TestStepReport
                {
                    Number = report.Steps.Count + 1,
                    Phase = phaseName,
                    DeviceId = assignment.DeviceId,
                    ParticipantName = command.ParticipantName,
                    ParticipantId = assignment.ParticipantId,
                    Role = assignment.Role,
                    InstanceMode = report.Participants.FirstOrDefault(p => string.Equals(p.DeviceId, assignment.DeviceId, StringComparison.OrdinalIgnoreCase))?.InstanceMode ?? "Unknown",
                    Action = "dispatch",
                    Description = "Dispatch the scenario phase to this device agent.",
                    Expected = "Agent executes the configured phase.",
                    Actual = result.ErrorMessage,
                    Status = "FAIL",
                    StartedAtUtc = DateTimeOffset.UtcNow,
                    CompletedAtUtc = DateTimeOffset.UtcNow,
                    ErrorMessage = result.ErrorMessage
                });
                report.Issues.Add($"{phaseName} / {assignment.DeviceId}: {result.ErrorMessage}");
            }
            return;
        }

        foreach (var step in result.Steps)
        {
            var reportStep = new TestStepReport
            {
                Phase = phaseName,
                DeviceId = assignment.DeviceId,
                ParticipantName = command.ParticipantName,
                ParticipantId = assignment.ParticipantId,
                Role = assignment.Role,
                InstanceMode = report.Participants.FirstOrDefault(p => string.Equals(p.DeviceId, assignment.DeviceId, StringComparison.OrdinalIgnoreCase))?.InstanceMode ?? "Unknown",
                Action = step.Action,
                ControlOrSelector = step.Selector,
                Description = step.Description,
                Expected = step.Expected,
                Actual = step.Actual,
                Status = step.Success ? "PASS" : "FAIL",
                StartedAtUtc = step.StartedAtUtc,
                CompletedAtUtc = step.CompletedAtUtc,
                ErrorMessage = step.ErrorMessage,
                PageUrl = step.PageUrl,
                PageTitle = step.PageTitle,
                Diagnostics = step.Diagnostics
            };
            if (string.Equals(step.Action, "wait-recording-status", StringComparison.OrdinalIgnoreCase))
            {
                var participant = report.Participants.FirstOrDefault(p => string.Equals(p.DeviceId, assignment.DeviceId, StringComparison.OrdinalIgnoreCase));
                if (participant is not null)
                {
                    lock (report)
                    {
                        participant.RecordingStatus = step.Actual.StartsWith("AVAILABLE", StringComparison.OrdinalIgnoreCase)
                            ? "AVAILABLE"
                            : step.Actual.StartsWith("UNAVAILABLE", StringComparison.OrdinalIgnoreCase) ? "UNAVAILABLE" : "NOT VERIFIED";
                        report.RecordingStatus = report.Participants.Any(p => p.RecordingStatus == "UNAVAILABLE")
                            ? "UNAVAILABLE"
                            : report.Participants.Where(p => p.Role.StartsWith("student", StringComparison.OrdinalIgnoreCase)).All(p => p.RecordingStatus == "AVAILABLE")
                                ? "AVAILABLE"
                                : "NOT VERIFIED";
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(step.ScreenshotBase64))
                reportStep.ScreenshotPath = await reports.WriteScreenshotAsync(report, assignment.DeviceId, step.StepNumber, step.ScreenshotBase64);
            lock (report)
            {
                reportStep.Number = report.Steps.Count + 1;
                report.Steps.Add(reportStep);
                if (!reportStep.Status.Equals("PASS", StringComparison.OrdinalIgnoreCase))
                    report.Issues.Add($"{phaseName} / {assignment.ParticipantName} ({assignment.DeviceId}) / {step.Action}: {(string.IsNullOrWhiteSpace(step.ErrorMessage) ? step.Actual : step.ErrorMessage)}".Trim());
            }
        }
        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            lock (report) report.Issues.Add($"Agent {assignment.DeviceId} returned: {result.ErrorMessage}");
        }
    }

    private async Task VerifyStudentRecordingAsync(TestRunReport report, ScenarioRunRequest request)
    {
        var students = request.Assignments.Where(assignment =>
            assignment.Role.StartsWith("student", StringComparison.OrdinalIgnoreCase) ||
            assignment.Role.Equals("member", StringComparison.OrdinalIgnoreCase)).ToArray();
        var checks = students.Select(assignment => ExecuteForDeviceAsync(report, "student recording status", assignment,
        [
            new BrowserStep
            {
                Action = "navigate",
                Description = "Open the student-side recording page after the host ends the meeting.",
                Url = report.RecordingUrl,
                TimeoutSeconds = 60,
                Expected = "The student's recording page for this Meeting ID opens."
            },
            new BrowserStep
            {
                Action = "wait-recording-status",
                Description = "Wait up to ten minutes for a student recording status; verify Available or explicit Unavailable.",
                Selector = request.Variables.TryGetValue("recordingStatusSelector", out var selector) ? selector : "",
                Value = request.Variables.TryGetValue("recordingUnavailableSelector", out var unavailableSelector) ? unavailableSelector : "",
                WaitSeconds = 600,
                TimeoutSeconds = 605,
                Expected = "A recording becomes Available, or the app explicitly reports Unavailable within ten minutes."
            }
        ])).ToArray();
        await Task.WhenAll(checks);
    }

    private static string ResolveRecordingUrl(ScenarioRunRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.RecordingUrl)) return request.RecordingUrl;
        if (!Uri.TryCreate(request.MeetingUrl, UriKind.Absolute, out var meetingUri) ||
            (meetingUri.Scheme != Uri.UriSchemeHttp && meetingUri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("meetingUrl must be an absolute HTTP(S) URL so the recording page URL can be derived.", nameof(request));
        return new Uri(meetingUri.GetLeftPart(UriPartial.Authority) + "/recordings/" + Uri.EscapeDataString(request.MeetingId)).ToString();
    }


    private static string GetRoleMode(string role)
    {
        if (IsHostRole(role)) return "Host";
        return "Member";
    }

    private static bool IsHostRole(string role) =>
        role.Equals("host", StringComparison.OrdinalIgnoreCase) || role.Equals("trainer", StringComparison.OrdinalIgnoreCase);

    private static string GetInstanceMode(AgentInfo agent)
    {
        if (agent.InstanceMode.Equals("Host", StringComparison.OrdinalIgnoreCase) || agent.DefaultRole.Equals("host", StringComparison.OrdinalIgnoreCase) || agent.DefaultRole.Equals("trainer", StringComparison.OrdinalIgnoreCase)) return "Host";
        if (agent.InstanceMode.Equals("Member", StringComparison.OrdinalIgnoreCase) || agent.DefaultRole.Equals("member", StringComparison.OrdinalIgnoreCase) || agent.DefaultRole.StartsWith("student", StringComparison.OrdinalIgnoreCase) || agent.DefaultRole.Equals("duplicate-student", StringComparison.OrdinalIgnoreCase)) return "Member";
        return agent.InstanceMode;
    }

    private static List<BrowserStep> ResolveSteps(ScenarioPhase phase, string role)
    {
        var output = new List<BrowserStep>();
        if (phase.RoleSteps.TryGetValue("all", out var all)) output.AddRange(all);
        if (role.StartsWith("student", StringComparison.OrdinalIgnoreCase) && phase.RoleSteps.TryGetValue("student", out var student) && !string.Equals(role, "student", StringComparison.OrdinalIgnoreCase)) output.AddRange(student);
        if (phase.RoleSteps.TryGetValue(role, out var exact)) output.AddRange(exact);
        return output;
    }

    private static BrowserStep Expand(BrowserStep source, IReadOnlyDictionary<string, string> variables, DeviceAssignment assignment)
    {
        string Replace(string input)
        {
            var result = input.Replace("{{deviceId}}", assignment.DeviceId, StringComparison.OrdinalIgnoreCase)
                .Replace("{{role}}", assignment.Role, StringComparison.OrdinalIgnoreCase)
                .Replace("{{participantName}}", string.IsNullOrWhiteSpace(assignment.ParticipantName) ? assignment.DeviceId : assignment.ParticipantName, StringComparison.OrdinalIgnoreCase)
                .Replace("{{participantId}}", assignment.ParticipantId, StringComparison.OrdinalIgnoreCase);
            foreach (var pair in variables) result = result.Replace("{{" + pair.Key + "}}", pair.Value, StringComparison.OrdinalIgnoreCase);
            return result;
        }
        return new BrowserStep
        {
            Action = Replace(source.Action), Description = Replace(source.Description), Selector = Replace(source.Selector), Value = Replace(source.Value), Url = Replace(source.Url), Key = Replace(source.Key), TimeoutSeconds = source.TimeoutSeconds, WaitSeconds = source.WaitSeconds, ContinueOnFailure = source.ContinueOnFailure, Expected = Replace(source.Expected), MatchMode = source.MatchMode, WifiAdapterName = Replace(source.WifiAdapterName)
        };
    }
}
