using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Trechto.TestContracts;

namespace Trechto.TestController.Services;

public sealed class ReportStore(IConfiguration configuration)
{
    private readonly ConcurrentDictionary<string, TestRunReport> _runs = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string _root = ResolveRoot(configuration["TestAutomation:ReportDirectory"] ?? "reports");

    public string GetJsonPath(string runId) => Path.Combine(_root, Safe(runId), $"{Safe(runId)}-report.json");
    public string GetHtmlPath(string runId) => Path.Combine(_root, Safe(runId), $"{Safe(runId)}-report.html");
    public string GetTextPath(string runId) => Path.Combine(_root, Safe(runId), "report.txt");

    public string? GetArtifactPath(string runId, string artifactPath)
    {
        var normalized = (artifactPath ?? string.Empty).Replace('\\', '/').TrimStart('/');
        if (normalized.StartsWith("artifacts/", StringComparison.OrdinalIgnoreCase)) normalized = normalized["artifacts/".Length..];
        // Current report artifacts are flat screenshot files, so reject any path/subfolder traversal.
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Contains('/') || normalized is "." or "..") return null;
        var artifactRoot = Path.GetFullPath(Path.Combine(_root, Safe(runId), "artifacts"));
        var path = Path.GetFullPath(Path.Combine(artifactRoot, normalized));
        var prefix = artifactRoot.EndsWith(Path.DirectorySeparatorChar) ? artifactRoot : artifactRoot + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    public async Task AddAsync(TestRunReport report)
    {
        _runs[report.RunId] = report;
        await SaveAsync(report);
    }

    public TestRunReport? GetInMemory(string runId) => _runs.TryGetValue(runId, out var report) ? Snapshot(report) : null;

    public async Task<TestRunReport?> GetAsync(string runId)
    {
        if (_runs.TryGetValue(runId, out var report)) return Snapshot(report);
        var path = GetJsonPath(runId);
        if (!File.Exists(path)) return null;
        try
        {
            await using var stream = File.OpenRead(path);
            report = await JsonSerializer.DeserializeAsync<TestRunReport>(stream, _jsonOptions);
            if (report is not null)
            {
                _runs[report.RunId] = report;
                return Snapshot(report);
            }
            return null;
        }
        catch { return null; }
    }

    private TestRunReport Snapshot(TestRunReport report)
    {
        lock (report)
        {
            var json = JsonSerializer.Serialize(report, _jsonOptions);
            return JsonSerializer.Deserialize<TestRunReport>(json, _jsonOptions) ?? new TestRunReport();
        }
    }

    public IReadOnlyList<object> List()
    {
        var inMemory = _runs.Values.Select(r => (object)new { r.RunId, r.ScenarioId, r.ScenarioName, r.MeetingId, r.Status, r.StartedAtUtc, r.CompletedAtUtc }).ToList();
        if (!Directory.Exists(_root)) return inMemory.OrderByDescending(x => GetStarted(x)).ToArray();
        var known = new HashSet<string>(_runs.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(_root, "*-report.json", SearchOption.AllDirectories))
        {
            try
            {
                var report = JsonSerializer.Deserialize<TestRunReport>(File.ReadAllText(path), _jsonOptions);
                if (report is null || !known.Add(report.RunId)) continue;
                inMemory.Add(new { report.RunId, report.ScenarioId, report.ScenarioName, report.MeetingId, report.Status, report.StartedAtUtc, report.CompletedAtUtc });
            }
            catch { /* Ignore partially written or invalid old reports. */ }
        }
        return inMemory.OrderByDescending(GetStarted).ToArray();
    }

    public async Task SaveAsync(TestRunReport report)
    {
        _runs[report.RunId] = report;
        var folder = Path.Combine(_root, Safe(report.RunId));
        Directory.CreateDirectory(folder);
        string json;
        string html;
        string text;
        lock (report)
        {
            report.ReportDirectory = folder;
            json = JsonSerializer.Serialize(report, _jsonOptions);
            html = BuildHtml(report);
            text = BuildText(report);
        }
        var jsonPath = GetJsonPath(report.RunId);
        var jsonTemp = jsonPath + ".tmp";
        await File.WriteAllTextAsync(jsonTemp, json, Encoding.UTF8);
        File.Move(jsonTemp, jsonPath, true);
        await File.WriteAllTextAsync(GetHtmlPath(report.RunId), html, Encoding.UTF8);
        await File.WriteAllTextAsync(GetTextPath(report.RunId), text, Encoding.UTF8);
    }

    public async Task<string> WriteScreenshotAsync(TestRunReport report, string deviceId, int stepNumber, string base64)
    {
        var folder = Path.Combine(_root, Safe(report.RunId), "artifacts");
        Directory.CreateDirectory(folder);
        var name = $"{DateTimeOffset.UtcNow:HHmmssfff}-{stepNumber:000}-{Safe(deviceId)}.png";
        var path = Path.Combine(folder, name);
        try { await File.WriteAllBytesAsync(path, Convert.FromBase64String(base64)); }
        catch { return ""; }
        return Path.Combine("artifacts", name).Replace('\\', '/');
    }

    private static string ResolveRoot(string path) => Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), path));
    private static string Safe(string value)
    {
        var cleaned = new string((value ?? "").Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
        return cleaned.Length > 0 ? cleaned : "item";
    }
    private static DateTimeOffset GetStarted(object value)
    {
        var prop = value.GetType().GetProperty("StartedAtUtc");
        return prop?.GetValue(value) is DateTimeOffset dt ? dt : DateTimeOffset.MinValue;
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

    private static string BuildText(TestRunReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"SCENARIO: {report.ScenarioName} ({report.ScenarioId})");
        sb.AppendLine($"RESULT: {report.Status}");
        sb.AppendLine($"MEETING ID: {report.MeetingId}");
        sb.AppendLine($"MEETING URL: {report.MeetingUrl}");
        sb.AppendLine($"STUDENT RECORDING URL: {report.RecordingUrl}");
        sb.AppendLine($"RUN ID: {report.RunId}");
        sb.AppendLine($"STARTED (UTC): {report.StartedAtUtc:O}");
        sb.AppendLine($"COMPLETED (UTC): {(report.CompletedAtUtc?.ToString("O") ?? "Still running")}");
        sb.AppendLine($"RECORDING STATUS: {report.RecordingStatus}");
        sb.AppendLine();
        sb.AppendLine("SCENARIO DESCRIPTION");
        sb.AppendLine(report.ScenarioDescription);
        sb.AppendLine();
        sb.AppendLine("USERS AND DEVICES");
        foreach (var participant in report.Participants)
            sb.AppendLine($"- {participant.ParticipantName}; role={participant.Role}; participant ID={participant.ParticipantId}; agent/device ID={participant.DeviceId}; mode={participant.InstanceMode}; device={participant.HostName} ({participant.OperatingSystem}); recording={participant.RecordingStatus}");
        sb.AppendLine();
        sb.AppendLine("DETAILED CHECKLIST");
        foreach (var step in report.Steps.OrderBy(step => step.StartedAtUtc).ThenBy(step => step.Number))
        {
            sb.AppendLine($"[{step.Status}] #{step.Number} {step.Phase} — {step.Description}");
            sb.AppendLine($"  Participant: {step.ParticipantName} (ID {step.ParticipantId}); role: {step.Role}; agent/device: {step.DeviceId}");
            sb.AppendLine($"  Control/action: {step.Action}; selector: {step.ControlOrSelector}");
            sb.AppendLine($"  Expected: {step.Expected}");
            sb.AppendLine($"  Actual: {step.Actual}");
            sb.AppendLine($"  Error: {(string.IsNullOrWhiteSpace(step.ErrorMessage) ? "(none)" : step.ErrorMessage)}");
            sb.AppendLine($"  URL/title: {step.PageUrl} | {step.PageTitle}");
            sb.AppendLine($"  Time: {step.StartedAtUtc:O} -> {step.CompletedAtUtc:O}");
            if (!string.IsNullOrWhiteSpace(step.ScreenshotPath)) sb.AppendLine($"  Evidence: {step.ScreenshotPath}");
            if (!string.IsNullOrWhiteSpace(step.Diagnostics))
            {
                sb.AppendLine("  Stream/browser health and diagnostics:");
                sb.AppendLine(step.Diagnostics);
            }
        }
        sb.AppendLine();
        sb.AppendLine("EXPECTED BEHAVIOUR");
        sb.AppendLine("Host-only chat visibility; students wait for the trainer; one active device per user; audio/video/screen sharing function as enabled; meeting lasts at least three minutes; trainer ends with End Call and returns to the User Page; student-side recording is available or explicitly Unavailable.");
        sb.AppendLine();
        sb.AppendLine("BUGS / REPRODUCTION DETAILS");
        if (report.Issues.Count == 0)
            sb.AppendLine(report.Status == "PASS"
                ? "PASS — Expected application behaviour was observed and no issues were identified."
                : "No configured check reported an issue. Review the coverage limitations and step evidence before treating this run as a pass.");
        else
        {
            for (var i = 0; i < report.Issues.Count; i++)
            {
                sb.AppendLine($"{i + 1}. Meeting ID: {report.MeetingId}; scenario: {report.ScenarioId}");
                sb.AppendLine($"   Issue: {report.Issues[i]}");
                var related = report.Steps.FirstOrDefault(step => !string.Equals(step.Status, "PASS", StringComparison.OrdinalIgnoreCase) &&
                    (report.Issues[i].Contains(step.DeviceId, StringComparison.OrdinalIgnoreCase) ||
                     report.Issues[i].Contains(step.Action, StringComparison.OrdinalIgnoreCase)));
                if (related is not null)
                {
                    sb.AppendLine($"   Affected participant/device: {related.ParticipantName} / {related.DeviceId} / {related.PageTitle}");
                    sb.AppendLine($"   Exact control: {related.Action} / {related.ControlOrSelector}");
                    sb.AppendLine($"   Reproduction: {related.Description}; expected: {related.Expected}; actual: {related.Actual}");
                    sb.AppendLine($"   Error: {related.ErrorMessage}");
                    sb.AppendLine($"   Recording/reconnection evidence: {related.Diagnostics}");
                }
            }
        }
        sb.AppendLine();
        sb.AppendLine("COVERAGE LIMITATIONS");
        foreach (var limitation in report.Limitations) sb.AppendLine($"- {limitation}");
        sb.AppendLine();
        sb.AppendLine("ADDITIONAL OBSERVATIONS");
        sb.AppendLine("RTP counters and browser media-element state are diagnostic evidence, not proof of physical audibility. Use screenshots and captured sender/receiver statistics when investigating media issues.");
        return sb.ToString();
    }

    private static string BuildHtml(TestRunReport r)
    {
        var total = r.Steps.Count;
        var passed = r.Steps.Count(s => string.Equals(s.Status, "PASS", StringComparison.OrdinalIgnoreCase));
        var failed = r.Steps.Count(s => string.Equals(s.Status, "FAIL", StringComparison.OrdinalIgnoreCase));
        var partial = r.Steps.Count(s => string.Equals(s.Status, "PARTIAL", StringComparison.OrdinalIgnoreCase));
        var running = r.Steps.Count(s => string.Equals(s.Status, "NotRun", StringComparison.OrdinalIgnoreCase));
        var elapsed = r.CompletedAtUtc.HasValue ? r.CompletedAtUtc.Value - r.StartedAtUtc : DateTimeOffset.UtcNow - r.StartedAtUtc;
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>").Append(E(r.ScenarioName)).Append(" report</title>");
        sb.Append("<style>body{font:15px/1.5 system-ui,Segoe UI,sans-serif;margin:28px;color:#1f2937;background:#fff}h1,h2{margin-bottom:.35rem}h2{margin-top:30px}code{background:#f3f4f6;padding:2px 5px;border-radius:4px;overflow-wrap:anywhere}.meta{display:grid;grid-template-columns:190px minmax(0,1fr);gap:6px 12px;max-width:1200px;margin:20px 0}.summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(125px,1fr));gap:10px;max-width:950px;margin:18px 0}.card{border:1px solid #d1d5db;border-radius:8px;padding:12px}.card b{display:block;font-size:24px}table{border-collapse:collapse;width:100%;font-size:13px;margin:8px 0 20px}th,td{border:1px solid #d1d5db;padding:8px;text-align:left;vertical-align:top;overflow-wrap:anywhere}th{background:#f3f4f6;position:sticky;top:0}.PASS{color:#166534;font-weight:700}.FAIL{color:#b91c1c;font-weight:700}.RUNNING,.PARTIAL,.NOTRUN,.QUEUED{color:#92400e;font-weight:700}pre{white-space:pre-wrap;max-width:100%;overflow:auto;font-size:12px}img.evidence{display:block;max-width:560px;max-height:360px;object-fit:contain;border:1px solid #ddd;margin-top:6px}details{max-width:850px}small{color:#4b5563}.warning{padding:12px;background:#fffbeb;border-left:4px solid #d97706;margin:16px 0}.issue{margin:8px 0} @media print{body{margin:8mm}th{position:static}img.evidence{max-height:250px}}</style></head><body>");
        sb.Append("<h1>").Append(E(r.ScenarioName)).Append("</h1><div>Scenario <code>").Append(E(r.ScenarioId)).Append("</code> · Overall status <strong class=\"").Append(E(r.Status.ToUpperInvariant())).Append("\">").Append(E(r.Status)).Append("</strong></div>");
        if (!string.IsNullOrWhiteSpace(r.ScenarioDescription)) sb.Append("<p>").Append(E(r.ScenarioDescription)).Append("</p>");
        sb.Append("<div class=\"summary\"><div class=\"card\">Total steps<b>").Append(total).Append("</b></div><div class=\"card\">Passed<b class=\"PASS\">").Append(passed).Append("</b></div><div class=\"card\">Failed<b class=\"FAIL\">").Append(failed).Append("</b></div><div class=\"card\">Partial<b class=\"PARTIAL\">").Append(partial).Append("</b></div><div class=\"card\">Not run<b class=\"NOTRUN\">").Append(running).Append("</b></div><div class=\"card\">Issues<b>").Append(r.Issues.Count).Append("</b></div></div>");
        sb.Append("<div class=\"meta\"><b>Run ID</b><span><code>").Append(E(r.RunId)).Append("</code></span><b>Meeting ID</b><span><code>").Append(E(r.MeetingId)).Append("</code></span><b>Meeting URL</b><span>").Append(E(r.MeetingUrl)).Append("</span><b>Recording URL</b><span>").Append(E(r.RecordingUrl)).Append("</span><b>Recording status</b><span>").Append(E(r.RecordingStatus)).Append("</span><b>Started (UTC)</b><span>").Append(E(r.StartedAtUtc.ToString("O"))).Append("</span><b>Completed (UTC)</b><span>").Append(E(r.CompletedAtUtc?.ToString("O") ?? "Still running")).Append("</span><b>Elapsed</b><span>").Append(E(elapsed.ToString("c"))).Append("</span><b>Report directory</b><span><code>").Append(E(r.ReportDirectory)).Append("</code></span></div>");

        sb.Append("<h2>Participants and device roles</h2><table><thead><tr><th>Agent/device ID</th><th>Participant ID</th><th>Participant</th><th>Scenario role</th><th>Chosen device mode</th><th>Recording status</th><th>Device host / OS</th></tr></thead><tbody>");
        foreach (var participant in r.Participants)
            sb.Append("<tr><td><code>").Append(E(participant.DeviceId)).Append("</code></td><td><code>").Append(E(participant.ParticipantId)).Append("</code></td><td>").Append(E(participant.ParticipantName)).Append("</td><td>").Append(E(participant.Role)).Append("</td><td>").Append(E(participant.InstanceMode)).Append("</td><td>").Append(E(participant.RecordingStatus)).Append("</td><td>").Append(E(participant.HostName)).Append("<br>").Append(E(participant.OperatingSystem)).Append("</td></tr>");
        sb.Append("</tbody></table>");

        if (r.RunVariables.Count > 0)
        {
            sb.Append("<h2>Run variables</h2><table><thead><tr><th>Name</th><th>Value</th></tr></thead><tbody>");
            foreach (var variable in r.RunVariables.OrderBy(p => p.Key))
            {
                if (variable.Key.Contains("token", StringComparison.OrdinalIgnoreCase) || variable.Key.Contains("password", StringComparison.OrdinalIgnoreCase) || variable.Key.Contains("secret", StringComparison.OrdinalIgnoreCase)) continue;
                sb.Append("<tr><td><code>").Append(E(variable.Key)).Append("</code></td><td>").Append(E(variable.Value)).Append("</td></tr>");
            }
            sb.Append("</tbody></table>");
        }

        sb.Append("<h2>Step-by-step timeline and evidence</h2><table><thead><tr><th># / phase</th><th>Device / role</th><th>Action / exact control</th><th>Expected</th><th>Actual result, failure and URL</th><th>Status</th><th>Start / finish / duration (UTC)</th><th>Evidence and diagnostics</th></tr></thead><tbody>");
        foreach (var step in r.Steps.OrderBy(x => x.StartedAtUtc).ThenBy(x => x.Number))
        {
            var duration = step.CompletedAtUtc - step.StartedAtUtc;
            sb.Append("<tr><td>").Append(step.Number).Append("<br>").Append(E(step.Phase)).Append("</td><td>").Append(E(step.ParticipantName)).Append("<br>participant ID: <code>").Append(E(step.ParticipantId)).Append("</code><br>agent/device: <code>").Append(E(step.DeviceId)).Append("</code><br>scenario role: ").Append(E(step.Role)).Append("<br>device mode: ").Append(E(step.InstanceMode)).Append("</td><td><b>").Append(E(step.Action)).Append("</b><br>").Append(E(step.Description)).Append("<br><b>Selector/control:</b><br><code>").Append(E(step.ControlOrSelector)).Append("</code></td><td>").Append(E(step.Expected)).Append("</td><td>").Append(E(step.Actual));
            if (!string.IsNullOrWhiteSpace(step.ErrorMessage)) sb.Append("<div class=\"warning\"><b>Error / reproduction clue:</b><br>").Append(E(step.ErrorMessage)).Append("</div>");
            if (!string.IsNullOrWhiteSpace(step.PageUrl)) sb.Append("<hr><b>URL:</b> ").Append(E(step.PageUrl));
            if (!string.IsNullOrWhiteSpace(step.PageTitle)) sb.Append("<br><b>Page title:</b> ").Append(E(step.PageTitle));
            sb.Append("</td><td class=\"").Append(E(step.Status.ToUpperInvariant())).Append("\">").Append(E(step.Status)).Append("</td><td>").Append(E(step.StartedAtUtc.ToString("O"))).Append("<br>").Append(E(step.CompletedAtUtc.ToString("O"))).Append("<br><b>").Append(E(duration.ToString("c"))).Append("</b></td><td>");
            if (!string.IsNullOrWhiteSpace(step.ScreenshotPath))
            {
                var path = E(step.ScreenshotPath);
                sb.Append("<a href=\"").Append(path).Append("\" target=\"_blank\">Open screenshot</a><a href=\"").Append(path).Append("\" target=\"_blank\"><img class=\"evidence\" src=\"").Append(path).Append("\" alt=\"Step screenshot\"></a>");
            }
            if (!string.IsNullOrWhiteSpace(step.Diagnostics)) sb.Append("<details><summary>Browser, media, console, request and page diagnostics</summary><pre>").Append(E(step.Diagnostics)).Append("</pre></details>");
            sb.Append("</td></tr>");
        }
        sb.Append("</tbody></table><h2>Known coverage gaps / limitations</h2>");
        if (r.Limitations.Count == 0) sb.Append("<p>None declared by this scenario.</p>");
        else { sb.Append("<ul>"); foreach (var gap in r.Limitations) sb.Append("<li>").Append(E(gap)).Append("</li>"); sb.Append("</ul>"); }
        sb.Append("<h2>Issues and next reproduction steps</h2>");
        if (r.Issues.Count == 0 && r.Status == "PASS") sb.Append("<p>PASS — Expected application behaviour was observed and no issues were identified.</p>");
        else if (r.Issues.Count == 0) sb.Append("<p>Configured checks completed without failures, but this scenario is marked PARTIAL because it has known coverage gaps.</p>");
        else { sb.Append("<ol>"); foreach (var issue in r.Issues) sb.Append("<li class=\"issue\">").Append(E(issue)).Append("</li>"); sb.Append("</ol>"); }
        sb.Append("<p><small>For a bug report, retain the run ID, scenario ID, Meeting ID, device/participant, exact action and selector, UTC timestamps, page URL, screenshot and diagnostics shown above. RTP statistics are browser-observed; they do not prove physical audibility, and recording availability cannot be claimed unless a recording-status assertion is configured.</small></p></body></html>");
        return sb.ToString();
    }
}
