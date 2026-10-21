using System.Text.Json;
using System.Text.Json.Serialization;
using Trechto.TestContracts;
using Trechto.TestController.Hubs;
using Trechto.TestController.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNameCaseInsensitive = true;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.WriteIndented = true;
});
builder.Services.AddSignalR(hubOptions => hubOptions.MaximumReceiveMessageSize = 20 * 1024 * 1024).AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.PropertyNameCaseInsensitive = true;
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddSingleton<AgentRegistry>();
builder.Services.AddSingleton<ScenarioCatalogService>();
builder.Services.AddSingleton<ReportStore>();
builder.Services.AddSingleton<ScenarioCoordinator>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

// The controller is intended for a private test network. Protect every control/report API with a token.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api") && !string.Equals(path.Value, "/api/health", StringComparison.OrdinalIgnoreCase))
    {
        var expected = builder.Configuration["TestAutomation:AdminToken"] ?? "CHANGE-ME-ADMIN-TOKEN";
        var supplied = context.Request.Headers["X-Admin-Token"].ToString();
        if (string.IsNullOrWhiteSpace(expected) || expected.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "Set TestAutomation:AdminToken in appsettings.json before using the API." });
            return;
        }
        if (!string.Equals(expected, supplied, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Missing or invalid X-Admin-Token." });
            return;
        }
    }
    await next();
});

app.MapGet("/", () => Results.Redirect("/index.html"));
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", utc = DateTimeOffset.UtcNow }));
app.MapHub<TestAgentHub>("/agentHub");

app.MapGet("/api/agents", (AgentRegistry registry) => Results.Ok(registry.GetAll()));
app.MapGet("/api/scenarios", (ScenarioCatalogService catalog) => Results.Ok(catalog.GetAll().Select(s => new { s.Id, s.Name, s.Description, requiredRoles = s.RequiredRoles, limitations = s.Limitations, phases = s.Phases.Count })));
app.MapPost("/api/agents/{deviceId}/commands", async (string deviceId, ManualCommandRequest request, AgentRegistry registry, CancellationToken ct) =>
{
    if (request.Steps.Count == 0) return (IResult)Results.BadRequest(new { error = "At least one step is required." });
    var command = new AgentCommand
    {
        DeviceId = deviceId,
        ScenarioId = request.ScenarioId,
        MeetingId = request.MeetingId,
        ParticipantName = request.ParticipantName,
        Role = request.Role,
        TimeoutSeconds = Math.Clamp(request.TimeoutSeconds, 5, 1800),
        Steps = request.Steps
    };
    var result = await registry.DispatchAsync(command, ct);
    if (result.Success) return (IResult)Results.Ok(result);
    return (IResult)Results.Problem(title: "Command failed", detail: result.ErrorMessage, statusCode: 502, extensions: new Dictionary<string, object?> { ["result"] = result });
});
app.MapPost("/api/scenarios/run", async (ScenarioRunRequest request, ScenarioCoordinator coordinator) =>
{
    if (string.IsNullOrWhiteSpace(request.ScenarioId)) return (IResult)Results.BadRequest(new { error = "scenarioId is required." });
    if (string.IsNullOrWhiteSpace(request.MeetingId)) return (IResult)Results.BadRequest(new { error = "meetingId is required." });
    if (string.IsNullOrWhiteSpace(request.MeetingUrl)) return (IResult)Results.BadRequest(new { error = "meetingUrl is required. Use your application's real join/meeting URL." });
    if (request.Assignments is null || request.Assignments.Count == 0) return (IResult)Results.BadRequest(new { error = "Provide at least one device assignment." });
    if (request.Assignments.Any(a => string.IsNullOrWhiteSpace(a.DeviceId) || string.IsNullOrWhiteSpace(a.Role))) return (IResult)Results.BadRequest(new { error = "Every assignment needs deviceId and role." });

    try
    {
        var report = await coordinator.StartAsync(request);
        return (IResult)Results.Accepted($"/api/runs/{report.RunId}", new { runId = report.RunId, reportUrl = $"/api/runs/{report.RunId}", htmlReportUrl = $"/api/runs/{report.RunId}/html", status = report.Status });
    }
    catch (KeyNotFoundException ex) { return (IResult)Results.NotFound(new { error = ex.Message }); }
});
app.MapGet("/api/runs", (ReportStore store) => Results.Ok(store.List()));
app.MapGet("/api/runs/{runId}", async (string runId, ReportStore store) =>
{
    var report = await store.GetAsync(runId);
    if (report is null) return (IResult)Results.NotFound();
    return (IResult)Results.Ok(report);
});
app.MapGet("/api/runs/{runId}/html", async (string runId, ReportStore store) =>
{
    var path = store.GetHtmlPath(runId);
    if (!File.Exists(path))
    {
        var report = await store.GetAsync(runId);
        if (report is null) return (IResult)Results.NotFound();
        await store.SaveAsync(report);
    }
    return File.Exists(path) ? (IResult)Results.File(path, "text/html; charset=utf-8") : Results.NotFound();
});
app.MapGet("/api/runs/{runId}/artifacts/{**artifactPath}", async (string runId, string artifactPath, ReportStore store) =>
{
    var path = store.GetArtifactPath(runId, artifactPath);
    if (path is null || !File.Exists(path)) return (IResult)Results.NotFound(new { error = "Report artifact not found." });
    var extension = Path.GetExtension(path).ToLowerInvariant();
    var contentType = extension switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".json" => "application/json", _ => "application/octet-stream" };
    return (IResult)Results.File(path, contentType);
});
app.MapGet("/api/runs/{runId}/download", async (string runId, ReportStore store) =>
{
    var path = store.GetJsonPath(runId);
    if (!File.Exists(path))
    {
        var report = await store.GetAsync(runId);
        if (report is null) return (IResult)Results.NotFound();
        await store.SaveAsync(report);
    }
    return File.Exists(path) ? (IResult)Results.File(path, "application/json", $"{runId}-report.json") : Results.NotFound();
});
app.MapGet("/api/runs/{runId}/report.txt", async (string runId, ReportStore store) =>
{
    var path = store.GetTextPath(runId);
    if (!File.Exists(path))
    {
        var report = await store.GetAsync(runId);
        if (report is null) return (IResult)Results.NotFound();
        await store.SaveAsync(report);
    }
    return File.Exists(path) ? (IResult)Results.File(path, "text/plain; charset=utf-8", "report.txt") : Results.NotFound();
});

app.Run();
