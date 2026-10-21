using Microsoft.AspNetCore.SignalR;
using Trechto.TestContracts;
using Trechto.TestController.Services;

namespace Trechto.TestController.Hubs;

public sealed class TestAgentHub(AgentRegistry registry, IConfiguration configuration) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var expected = configuration["TestAutomation:AgentToken"] ?? "CHANGE-ME-AGENT-TOKEN";
        var supplied = Context.GetHttpContext()?.Request.Headers["X-Agent-Token"].ToString() ?? "";
        if (string.IsNullOrWhiteSpace(expected) || expected.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase) || !string.Equals(expected, supplied, StringComparison.Ordinal))
        {
            Context.Abort();
            return;
        }
        await base.OnConnectedAsync();
    }

    public Task RegisterAgent(AgentRegistration registration)
    {
        if (string.IsNullOrWhiteSpace(registration.DeviceId)) throw new HubException("DeviceId is required.");
        registry.Register(Context.ConnectionId, registration);
        return Task.CompletedTask;
    }

    public Task Heartbeat(string deviceId) => registry.Heartbeat(Context.ConnectionId, deviceId);

    public Task ReportCommandResult(AgentCommandResult result)
    {
        registry.Complete(result);
        return Task.CompletedTask;
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        registry.MarkDisconnected(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
