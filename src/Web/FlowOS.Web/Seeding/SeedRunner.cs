// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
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
        // flowos-ops#1085. Three cases, and until now two of them were the same code path.
        //
        // An unrecognised value selected the empty list exactly like a deliberate `off`, so a typo in
        // a `.env` produced a boot that seeded nothing and looked perfect. Throwing is what the issue
        // asks for in as many words — «an environment whose seed profile is unset is a question, not
        // a default» — and it is safe to throw here because the recognised no-op answers (unset,
        // empty, `off`) are checked first: production, which sets nothing, cannot reach this line.
        if (!SeedProfile.IsRecognised(profile))
            throw new InvalidOperationException(
                $"seed.unknown_profile (FLOWOS_SEED_PROFILE='{profile}' matches no seed profile — "
              + "use one of: demo, dev-rich, multi-tenant, reference, off)");

        var selected = SeedProfile.ScenariosFor(profile);
        if (selected.Count == 0)
        {
            // Said once per boot, at Information, because the state this describes is invisible
            // everywhere else: staging spent months on the wrong profile and every surface a human
            // reads — the container, the deploy, the health check — was green throughout.
            _logger.LogInformation(
                "Seeding is off: FLOWOS_SEED_PROFILE={Profile} selects no scenarios.",
                string.IsNullOrWhiteSpace(profile) ? "(unset)" : profile);
            return;
        }

        _logger.LogInformation(
            "Seed profile '{Profile}' selects {Count} scenario(s) in {Environment}: {Scenarios}",
            profile, selected.Count, environmentName, string.Join(", ", selected));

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
            // #12792 — a scope of its own: a save that failed leaves its row tracked on the scope's context, and the next save of a later scenario would write it again and fail too.
            await using var scope = services.CreateAsyncScope();
            try
            {
                await scenario.SeedAsync(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!scenario.FailFast)
            {
                _logger.LogError(ex, "Seed scenario '{Scenario}' failed; remaining scenarios will still run.", name);
            }
            catch (Exception ex)
            {
                // #5353 — a fail-fast scenario failing means the profile that explicitly named it cannot
                // deliver what it promised. Logged at Error (same level the swallowed path used, so a
                // reader grepping for it finds it either way) and rethrown: on staging, where no
                // log-based alerting exists to catch the swallowed version, a loud boot failure is the
                // only way this ever reaches anyone.
                _logger.LogError(ex, "Seed scenario '{Scenario}' failed and is fail-fast; aborting the seed run.", name);
                throw;
            }
        }
    }
}
