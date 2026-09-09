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
            try
            {
                await scenario.SeedAsync(services, cancellationToken).ConfigureAwait(false);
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

        await WearTheHatTheyHoldAsync(services).ConfigureAwait(false);
    }

    // A SEEDED TEACHER MUST SIGN IN AS A TEACHER (#2768).
    //
    // No scenario ever set ActiveFacetRole, so every demo account carried null — and MainLayout falls
    // back to held[0], which is always Student. Signing in as s6.teacher therefore rendered the STUDENT
    // стрічка, and s7.host the same. That is not a cosmetic default: the creator half of the product
    // lives on SHARED routes (/me/feed?group=clients|payments|slots|…) whose content is chosen by the
    // ACTIVE FACET, not by the URL. Only /admin/* was ever reachable, because MainLayout reconciles the
    // facet from that route prefix.
    //
    // So the verification harness — cdpshot, shot-all, claims.js — logged in as the host and screenshotted
    // the student's app, believing it had covered the host's. Every creator feed group was outside its
    // reach, and that is exactly where six of the twelve bugs of #1612 were sitting: not defects that
    // slipped past the gate, defects the gate could never see. A fixture that cannot reach a surface is a
    // guard over an empty set.
    //
    // The facet is a REMEMBERED CHOICE, so seeding one is seeding the choice a real teacher makes once on
    // their first visit — not a new authorisation. Held roles are still the authority: SetActiveFacet
    // refuses a non-facet role, and ActiveFacetClient re-checks the role is still theirs on every read.
    //
    // THIS IS A FIXTURE, AND IT IS NOT THE FIX FOR THE PRODUCT BUG BEHIND IT (#2777).
    // The activation endpoints have the same hole: «стати викладачем» adds the Teacher role and never
    // sets the facet, so a real person who activates a facet is still handed the student's shell — the
    // creator half of the app has no door, which is why neither a human nor this harness ever walked in.
    // It matters that the two stay separate: a seed that quietly hands the harness a facet the product
    // never grants would turn this suite green over a broken door, which is worse than no suite at all.
    // Seeded accounts are created straight through UserManager and never touch the activation endpoint,
    // so this pass is still needed after #2777 lands — it stands in for the one explicit choice a real
    // creator makes, nothing more, and it cannot mask #2777's own claim, which goes through the endpoint.
    private async Task WearTheHatTheyHoldAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        // Best-effort convenience over whatever scenarios ran: a host without an Identity stack (a unit
        // test seeding a recording scenario against an empty provider, e.g.) has no users to re-hat, so
        // resolve softly and no-op rather than throw — the seed pass must never take the run down.
        var users = scope.ServiceProvider.GetService<UserManager<FlowOSUser>>();
        if (users is null)
            return;

        foreach (var user in users.Users.Where(u => u.ActiveFacetRole == null).ToList())
        {
            // Host outranks Teacher: an account holding both is a studio owner, and the owner's shell is
            // the one with something to see. A Student-only account needs no seeding — held[0] is already
            // the hat they wear.
            var facet = await users.IsInRoleAsync(user, FlowOSRoles.Host).ConfigureAwait(false)
                ? FlowOSRoles.Host
                : await users.IsInRoleAsync(user, FlowOSRoles.Teacher).ConfigureAwait(false)
                    ? FlowOSRoles.Teacher
                    : null;

            if (facet is null)
                continue;

            user.SetActiveFacet(facet);
            var result = await users.UpdateAsync(user).ConfigureAwait(false);
            if (!result.Succeeded)
                _logger.LogWarning("Could not seed the active facet for '{Email}'.", user.Email);
        }
    }
}
