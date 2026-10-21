using System.Text.Json;
using Trechto.TestContracts;

namespace Trechto.TestController.Services;

public sealed class ScenarioCatalogService(IWebHostEnvironment environment)
{
    private readonly ScenarioCatalog _catalog = Load(environment);

    public IReadOnlyList<ScenarioDefinition> GetAll() => _catalog.Scenarios;
    public ScenarioDefinition Get(string id) => _catalog.Scenarios.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException($"Scenario '{id}' was not found in scenarios.json.");

    private static ScenarioCatalog Load(IWebHostEnvironment environment)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "scenarios.json");
        if (!File.Exists(path)) path = Path.Combine(environment.ContentRootPath, "scenarios.json");
        if (!File.Exists(path)) throw new FileNotFoundException("Could not find scenarios.json beside the TestController app.", path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var catalog = JsonSerializer.Deserialize<ScenarioCatalog>(File.ReadAllText(path), options) ?? new ScenarioCatalog();
        foreach (var scenario in catalog.Scenarios)
        foreach (var phase in scenario.Phases)
        {
            phase.RoleSteps = new Dictionary<string, List<BrowserStep>>(phase.RoleSteps, StringComparer.OrdinalIgnoreCase);
        }
        return catalog;
    }
}
