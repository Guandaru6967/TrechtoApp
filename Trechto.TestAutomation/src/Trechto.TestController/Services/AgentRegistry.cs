using System.Collections.Concurrent;
using Trechto.TestContracts;
using Trechto.TestController.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Trechto.TestController.Services;

public sealed class AgentRegistry(IHubContext<TestAgentHub> hub)
{
    private readonly ConcurrentDictionary<string, AgentInfo> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<AgentCommandResult>> _pending = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string connectionId, AgentRegistration registration)
    {
        var now = DateTimeOffset.UtcNow;
        _agents.AddOrUpdate(registration.DeviceId,
            _ => new AgentInfo { DeviceId = registration.DeviceId, DisplayName = registration.DisplayName, DefaultRole = registration.DefaultRole, InstanceMode = registration.InstanceMode, ParticipantId = registration.ParticipantId, DefaultMeetingId = registration.DefaultMeetingId, DefaultMeetingUrl = registration.DefaultMeetingUrl, HostName = registration.HostName, OperatingSystem = registration.OperatingSystem, AgentVersion = registration.AgentVersion, ConnectionId = connectionId, Connected = true, ConnectedAtUtc = now, LastSeenUtc = now },
            (_, old) => new AgentInfo { DeviceId = registration.DeviceId, DisplayName = registration.DisplayName, DefaultRole = registration.DefaultRole, InstanceMode = registration.InstanceMode, ParticipantId = registration.ParticipantId, DefaultMeetingId = registration.DefaultMeetingId, DefaultMeetingUrl = registration.DefaultMeetingUrl, HostName = registration.HostName, OperatingSystem = registration.OperatingSystem, AgentVersion = registration.AgentVersion, ConnectionId = connectionId, Connected = true, ConnectedAtUtc = now, LastSeenUtc = now });
    }

    public Task Heartbeat(string connectionId, string deviceId)
    {
        if (_agents.TryGetValue(deviceId, out var agent) && agent.ConnectionId == connectionId) agent.LastSeenUtc = DateTimeOffset.UtcNow;
        return Task.CompletedTask;
    }

    public void MarkDisconnected(string connectionId)
    {
        foreach (var pair in _agents)
        {
            if (pair.Value.ConnectionId == connectionId)
            {
                pair.Value.Connected = false;
                pair.Value.LastSeenUtc = DateTimeOffset.UtcNow;
            }
        }
    }

    public IReadOnlyList<AgentInfo> GetAll() => _agents.Values.OrderBy(a => a.DeviceId).ToArray();

    public async Task<AgentCommandResult> DispatchAsync(AgentCommand command, CancellationToken cancellationToken = default)
    {
        if (!_agents.TryGetValue(command.DeviceId, out var agent) || !agent.Connected || string.IsNullOrWhiteSpace(agent.ConnectionId))
        {
            return new AgentCommandResult { DeviceId = command.DeviceId, ScenarioId = command.ScenarioId, MeetingId = command.MeetingId, Success = false, ErrorMessage = $"Device '{command.DeviceId}' is not connected to the controller." };
        }

        command.CommandId = Guid.NewGuid().ToString("N");
        var completion = new TaskCompletionSource<AgentCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[command.CommandId] = completion;
        try
        {
            await hub.Clients.Client(agent.ConnectionId).SendCoreAsync("ExecuteCommand", [command], cancellationToken);
            var timeout = TimeSpan.FromSeconds(Math.Clamp(command.TimeoutSeconds, 5, 1800));
            var finished = await Task.WhenAny(completion.Task, Task.Delay(timeout, cancellationToken));
            if (finished != completion.Task)
            {
                return new AgentCommandResult { CommandId = command.CommandId, DeviceId = command.DeviceId, ScenarioId = command.ScenarioId, MeetingId = command.MeetingId, Success = false, ErrorMessage = $"Timed out waiting {timeout.TotalSeconds:0}s for agent '{command.DeviceId}' to finish. It may be offline or still restoring its network." };
            }
            return await completion.Task;
        }
        catch (Exception ex)
        {
            return new AgentCommandResult { CommandId = command.CommandId, DeviceId = command.DeviceId, ScenarioId = command.ScenarioId, MeetingId = command.MeetingId, Success = false, ErrorMessage = ex.Message };
        }
        finally
        {
            _pending.TryRemove(command.CommandId, out _);
        }
    }

    public void Complete(AgentCommandResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.CommandId) && _pending.TryGetValue(result.CommandId, out var source)) source.TrySetResult(result);
    }
}
