using Microsoft.AspNetCore.SignalR.Client;
using System.Runtime.InteropServices;
using Trechto.TestAgent;
using Trechto.TestContracts;

var options = AgentOptions.Load(args);
if (args.Contains("--capture-storage-state", StringComparer.OrdinalIgnoreCase))
{
    if (string.IsNullOrWhiteSpace(options.Browser.StorageStatePath))
        throw new ArgumentException("Pass --storage-state <path> for the browser state output.");
    if (string.IsNullOrWhiteSpace(options.Agent.DefaultMeetingUrl))
        throw new ArgumentException("Pass --meeting-url <url> for the authenticated Trechto page.");
    if (Console.IsInputRedirected)
        throw new InvalidOperationException("Storage-state capture requires an interactive console.");

    await CaptureStorageStateAsync(options.Agent.DefaultMeetingUrl, options.Browser.StorageStatePath, options.Browser.Channel);
    return 0;
}
if (string.IsNullOrWhiteSpace(options.Agent.AgentToken) || options.Agent.AgentToken.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("ERROR: set Agent:AgentToken in appsettings.json or pass --token <shared-agent-token>.");
    return 2;
}
var selection = ChooseInstanceMode(options.Agent.DefaultRole);
options.Agent.DefaultRole = selection.DefaultRole;
options.Agent.ParticipantId = ChooseParticipantId(selection.InstanceMode, options.Agent.ParticipantId);
if (string.IsNullOrWhiteSpace(options.Agent.DeviceId) || options.Agent.DeviceId.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
{
    options.Agent.DeviceId = Console.IsInputRedirected
        ? $"{Environment.MachineName}-{Guid.NewGuid():N}"
        : Prompt("Unique agent/device ID", $"{Environment.MachineName}-{Guid.NewGuid():N}");
}
if (!Console.IsInputRedirected)
{
    options.Agent.DefaultMeetingId = Prompt("Default Meeting ID for controller runs", options.Agent.DefaultMeetingId);
    options.Agent.DefaultMeetingUrl = Prompt("Default meeting URL", options.Agent.DefaultMeetingUrl);
}

Console.WriteLine("Trechto Test Agent");
Console.WriteLine($" Device : {options.Agent.DeviceId} ({options.Agent.DisplayName})");
Console.WriteLine($" Mode   : {selection.InstanceMode}");
Console.WriteLine($" Role   : {options.Agent.DefaultRole}");
Console.WriteLine($" User ID: {options.Agent.ParticipantId}");
Console.WriteLine($" Meeting: {options.Agent.DefaultMeetingId}");
Console.WriteLine($" Server : {options.Agent.ControllerUrl}");
Console.WriteLine(" Browser: " + (options.Browser.Channel.Length == 0 ? "Playwright Chromium" : options.Browser.Channel) + (options.Browser.Headless ? " (headless)" : " (visible)"));
Console.WriteLine("Keep this process running during test execution. Ctrl+C exits.");

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
await using var browser = new BrowserSession(options.Browser, options.Agent.DeviceId, options.Agent.ControllerUrl);
var registration = new AgentRegistration
{
    DeviceId = options.Agent.DeviceId,
    DisplayName = string.IsNullOrWhiteSpace(options.Agent.DisplayName) ? options.Agent.DeviceId : options.Agent.DisplayName,
    DefaultRole = options.Agent.DefaultRole,
    InstanceMode = selection.InstanceMode,
    ParticipantId = options.Agent.ParticipantId,
    DefaultMeetingId = options.Agent.DefaultMeetingId,
    DefaultMeetingUrl = options.Agent.DefaultMeetingUrl,
    HostName = Environment.MachineName,
    OperatingSystem = RuntimeInformation.OSDescription,
    AgentVersion = "1.0.0"
};

var hubUrl = options.Agent.ControllerUrl.TrimEnd('/') + "/agentHub";
var connection = new HubConnectionBuilder()
    .WithUrl(hubUrl, hubOptions => hubOptions.Headers["X-Agent-Token"] = options.Agent.AgentToken)
    .WithAutomaticReconnect()
    .Build();

connection.On<AgentCommand>("ExecuteCommand", async command =>
{
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Execute {command.ScenarioId} / {command.CommandId} ({command.Steps.Count} step(s))");
    AgentCommandResult result;
    try { result = await browser.ExecuteAsync(command); }
    catch (Exception ex)
    {
        result = new AgentCommandResult { CommandId = command.CommandId, DeviceId = registration.DeviceId, ScenarioId = command.ScenarioId, MeetingId = command.MeetingId, Success = false, ErrorMessage = ex.ToString(), StartedAtUtc = DateTimeOffset.UtcNow, CompletedAtUtc = DateTimeOffset.UtcNow };
    }
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Finished {command.ScenarioId}: {(result.Success ? "PASS" : "FAIL")} ({result.Steps.Count} step(s))");
    foreach (var step in result.Steps.Where(s => !s.Success)) Console.WriteLine($"  FAIL step {step.StepNumber} {step.Action}: {step.ErrorMessage}");
    await SendResultWhenReconnectedAsync(connection, result, cancellation.Token);
});

connection.Reconnecting += error =>
{
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Controller connection lost; retrying. {error?.Message}");
    return Task.CompletedTask;
};
connection.Reconnected += async _ =>
{
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Reconnected to controller.");
    try { await connection.InvokeAsync("RegisterAgent", registration); } catch (Exception ex) { Console.WriteLine("Re-register warning: " + ex.Message); }
};
connection.Closed += error =>
{
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Controller connection closed: {error?.Message}");
    return Task.CompletedTask;
};

try
{
    while (!cancellation.IsCancellationRequested)
    {
        try
        {
            if (connection.State == HubConnectionState.Disconnected)
            {
                Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Connecting to {hubUrl} ...");
                await connection.StartAsync(cancellation.Token);
                await connection.InvokeAsync("RegisterAgent", registration, cancellation.Token);
                Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Registered and ready.");
            }
            if (connection.State == HubConnectionState.Connected)
            {
                try { await connection.InvokeAsync("Heartbeat", registration.DeviceId, cancellation.Token); } catch { }
            }
            await Task.Delay(TimeSpan.FromSeconds(10), cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
        catch (Exception ex)
        {
            Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Connection/heartbeat error: {ex.Message}");
            try { await Task.Delay(TimeSpan.FromSeconds(4), cancellation.Token); } catch (OperationCanceledException) { break; }
        }
    }
}
finally
{
    try { await connection.DisposeAsync(); } catch { }
}
return 0;

static async Task CaptureStorageStateAsync(string url, string storageStatePath, string channel)
{
    using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
    await using var browser = await playwright.Chromium.LaunchAsync(new Microsoft.Playwright.BrowserTypeLaunchOptions
    {
        Headless = false,
        Channel = string.IsNullOrWhiteSpace(channel) ? null : channel
    });
    var context = await browser.NewContextAsync();
    var page = await context.NewPageAsync();
    await page.GotoAsync(url, new Microsoft.Playwright.PageGotoOptions
    {
        WaitUntil = Microsoft.Playwright.WaitUntilState.DOMContentLoaded,
        Timeout = 60000
    });

    Console.WriteLine("Sign in as the intended test user in the browser, then press Enter here to save the session.");
    Console.ReadLine();

    var fullPath = Path.GetFullPath(storageStatePath);
    Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
    await context.StorageStateAsync(new() { Path = fullPath });
    Console.WriteLine($"Saved authenticated browser state to {fullPath}");
    await context.CloseAsync();
}

static async Task SendResultWhenReconnectedAsync(HubConnection connection, AgentCommandResult result, CancellationToken cancellationToken)
{
    var deadline = DateTimeOffset.UtcNow.AddMinutes(4);
    Exception? lastError = null;
    while (DateTimeOffset.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
    {
        if (connection.State == HubConnectionState.Connected)
        {
            try
            {
                await connection.InvokeAsync("ReportCommandResult", result, cancellationToken);
                return;
            }
            catch (Exception ex) { lastError = ex; }
        }
        try { await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken); }
        catch (OperationCanceledException) { return; }
    }
    Console.WriteLine("WARNING: result was not delivered to controller before retry deadline. " + lastError?.Message);
}


static (string InstanceMode, string DefaultRole) ChooseInstanceMode(string configuredRole)
{
    var role = (configuredRole ?? "ask").Trim();
    if (role.Equals("ask", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine();
        Console.WriteLine("Choose the Trechto participant mode for THIS physical device:");
        Console.WriteLine("  H = Host / Trainer");
        Console.WriteLine("  M = Member / Student");
        while (true)
        {
            Console.Write("Select H or M: ");
            var input = Console.IsInputRedirected ? "" : Console.ReadLine()?.Trim();
            if (string.Equals(input, "H", StringComparison.OrdinalIgnoreCase) || string.Equals(input, "HOST", StringComparison.OrdinalIgnoreCase) || string.Equals(input, "TRAINER", StringComparison.OrdinalIgnoreCase))
                return ("Host", "host");
            if (string.Equals(input, "M", StringComparison.OrdinalIgnoreCase) || string.Equals(input, "MEMBER", StringComparison.OrdinalIgnoreCase) || string.Equals(input, "STUDENT", StringComparison.OrdinalIgnoreCase))
                return ("Member", "member");
            if (Console.IsInputRedirected)
                throw new InvalidOperationException("Agent role is set to 'ask' but stdin is redirected. Pass --role host or --role member (or an existing trainer/student-N role)." );
            Console.WriteLine("Please enter H for Host or M for Member.");
        }

    }

    if (role.Equals("host", StringComparison.OrdinalIgnoreCase) || role.Equals("trainer", StringComparison.OrdinalIgnoreCase))
        return ("Host", role.Equals("trainer", StringComparison.OrdinalIgnoreCase) ? "trainer" : "host");
    if (role.Equals("member", StringComparison.OrdinalIgnoreCase) || role.Equals("student", StringComparison.OrdinalIgnoreCase) || role.StartsWith("student-", StringComparison.OrdinalIgnoreCase) || role.Equals("duplicate-student", StringComparison.OrdinalIgnoreCase))
        return ("Member", role.Equals("student", StringComparison.OrdinalIgnoreCase) ? "member" : role);

    throw new InvalidOperationException($"Unsupported agent role '{role}'. Choose 'ask', 'host', 'member', 'trainer', or a scenario member role such as 'student-1'.");
}

static string ChooseParticipantId(string mode, string configuredId)
{
    if (!string.IsNullOrWhiteSpace(configuredId) && !configuredId.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
        return configuredId;

    if (mode.Equals("Host", StringComparison.OrdinalIgnoreCase))
        return Console.IsInputRedirected
            ? throw new InvalidOperationException("Host mode requires --participant-id with the trainer's application user ID when stdin is redirected.")
            : Prompt("Trainer/host application user ID", "");

    var generated = Guid.NewGuid().ToString("N");
    Console.WriteLine($"Generated member participant ID: {generated}");
    return generated;
}

static string Prompt(string label, string suggested)
{
    while (true)
    {
        Console.Write($"{label}{(string.IsNullOrWhiteSpace(suggested) ? "" : $" [{suggested}]")}: ");
        var input = Console.ReadLine()?.Trim();
        if (!string.IsNullOrWhiteSpace(input)) return input;
        if (!string.IsNullOrWhiteSpace(suggested)) return suggested;
    }
}
