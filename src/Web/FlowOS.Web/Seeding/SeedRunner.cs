using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Seeding;

/// <summary>
/// Runs the seed scenarios selected by the active <c>FLOWOS_SEED_PROFILE</c>. Hard-guards
/// Production: seeding configured against a Production environment throws, so a misconfigured
/// deploy fails loudly rather than writing synthetic data to production.
/// </summary>
internal sealed class SeedRunner
{
    private readonly IReadOnlyList<ISeedScenario> _scenarios;
    private readonly ILogger<SeedRunner> _logger;

    public SeedRunner(IEnumerable<ISeedScenario> scenarios, ILogger<SeedRunner> logger)
    {
        _scenarios = scenarios.ToList();
        _logger = logger;
    }

    public async Task RunAsync(string environmentName, string? profile, IServiceProvider services, CancellationToken cancellationToken)
    {
        var selected = SeedProfile.ScenariosFor(profile);
        if (selected.Count == 0)
            return;

        if (string.Equals(environmentName, "Production", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "seed.forbidden_in_production (FLOWOS_SEED_PROFILE must not select scenarios in Production)");

        foreach (var name in selected)
        {
            var scenario = _scenarios.FirstOrDefault(s => s.Name == name);
            if (scenario is null)
            {
                _logger.LogWarning("Seed scenario '{Scenario}' is selected by profile '{Profile}' but not registered.", name, profile);
                continue;
            }

            _logger.LogInformation("Seeding scenario '{Scenario}' (profile '{Profile}').", name, profile);
            try
            {
                await scenario.SeedAsync(services, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Seed scenario '{Scenario}' failed; remaining scenarios will still run.", name);
            }
        }
    }
}
