// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 2 — the reset of a stand state as a NEW GENERATION, option B of the design the owner chose (20.11): the current generation is ARCHIVED under tombstone names, then the
// state's scenarios run again, unchanged, then the cross-cutting ones, and find nothing under their constants, so they seed a fresh generation under the same names. No row is deleted here: an archived space is renamed and
// deactivated, an archived account gives up its keys and its sessions (the existing erased-account path, DEC-303) — both are hidden from sign-in, the catalogue, search and the public pages, and a
// later layer purges them on a schedule.
//
// What may be reset: a state that has data and whose every account lives on a stand domain (StandScope). A state that owns a real-looking account — the reference studio «Синтез» — is refused,
// because the archive would take a person's account with it. Production is refused by name before anything is read; the door that calls this does not exist there either.
internal sealed class StandStateReset
{
    private readonly IServiceProvider _services;
    private readonly bool _isProduction;
    private readonly TimeProvider _clock;
    private readonly ILogger<StandStateReset> _logger;

    public StandStateReset(IServiceProvider services, Microsoft.Extensions.Hosting.IHostEnvironment environment, TimeProvider clock, ILogger<StandStateReset> logger)
    {
        _services = services;
        _isProduction = environment.IsProduction();
        _clock = clock;
        _logger = logger;
    }

    public async Task<StandResetResult> ResetAsync(string stateName, CancellationToken cancellationToken)
    {
        var state = Resolve(stateName);

        var generation = _clock.GetUtcNow().ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var archived = await ArchiveAsync(state, generation, cancellationToken).ConfigureAwait(false);

        var seeded = new List<string>();
        var scenarios = _services.GetServices<ISeedScenario>().ToDictionary(s => s.Name, StringComparer.Ordinal);
        foreach (var name in state.Scenarios)
        {
            if (!scenarios.TryGetValue(name, out var scenario))
                throw new InvalidOperationException("stand.scenario_not_registered");

            await scenario.SeedAsync(_services, cancellationToken).ConfigureAwait(false);
            seeded.Add(name);
        }

        // #13508 — what a boot runs after every scenario must run after a reset too, or the new generation is left as no boot leaves it: the accounts of a scenario that
        // does not confirm its own synthetic phone would stand behind the unconfirmed-phone gate until the next restart.
        foreach (var name in StandCatalog.CrossCutting.Keys)
        {
            if (!scenarios.TryGetValue(name, out var scenario))
                throw new InvalidOperationException("stand.scenario_not_registered");

            await scenario.SeedAsync(_services, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Stand state {State} reset to a new generation {Generation}: {Spaces} space(s) and {Accounts} account(s) archived, {Scenarios} scenario(s) seeded",
            state.Name, generation, archived.Spaces, archived.Accounts, seeded.Count);
        return new StandResetResult(state.Name, generation, archived.Spaces, archived.Accounts, seeded);
    }

    // FlowOS#11048, layer 3 (D7) — the end of a SESSION state: a generation made for one agent session expires, and the expiry only hides it — the same archive a reset starts with, nothing seeded after —
    // so the next purge erases it. WHEN a session ends is the ops side's (its take lock and TTL); this is the app half that the ops expiry calls.
    public async Task<StandResetResult> ArchiveStateAsync(string stateName, CancellationToken cancellationToken)
    {
        var state = Resolve(stateName);
        var generation = _clock.GetUtcNow().ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var archived = await ArchiveAsync(state, generation, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Stand state {State} archived at {Generation}: {Spaces} space(s) and {Accounts} account(s) hidden, nothing seeded", state.Name, generation, archived.Spaces, archived.Accounts);
        return new StandResetResult(state.Name, generation, archived.Spaces, archived.Accounts, []);
    }

    private StandState Resolve(string stateName)
    {
        if (_isProduction)
            throw new InvalidOperationException("stand.forbidden_in_production");

        var state = StandCatalog.Find(stateName) ?? throw new InvalidOperationException("stand.state_unknown");
        if (!state.HasData)
            throw new InvalidOperationException("stand.state_has_no_data");
        if (!StandScope.IsResettable(state))
            throw new InvalidOperationException("stand.state_not_resettable");
        return state;
    }

    // Idempotent: a space already renamed is not found under its old slug, an account already erased is skipped, so a second archive of the same generation changes nothing.
    internal async Task<(int Spaces, int Accounts)> ArchiveAsync(StandState state, string generation, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var tenants = _services.GetRequiredService<ITenantRepository>();
        var users = _services.GetRequiredService<UserManager<FlowOSUser>>();

        var spaces = 0;
        foreach (var slug in state.Spaces)
        {
            if (await tenants.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false) is not { } tenant)
                continue;

            // Two archives of one state inside the same second share a generation, so the second must not take the first's tombstone slug (ix_tenants_slug).
            var tombstone = TombstoneSlug(generation, slug);
            while (await tenants.FindBySlugAsync(tombstone, cancellationToken).ConfigureAwait(false) is not null)
                tombstone += "-x";
            tenant.ChangeSlug(tombstone);
            tenant.Deactivate("stand-reset", $"stand state {state.Name} reset to a new generation", now);
            await tenants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            spaces++;
        }

        var accounts = 0;
        var owned = new List<FlowOSUser>();
        foreach (var email in state.Accounts)
            if (await users.FindByEmailAsync(email).ConfigureAwait(false) is { } byEmail)
                owned.Add(byEmail);
        foreach (var domain in state.AccountDomains)
            owned.AddRange(users.Users.Where(u => u.NormalizedEmail != null && u.NormalizedEmail.EndsWith("@" + domain.ToUpperInvariant())).ToList());

        foreach (var user in owned.DistinctBy(u => u.Id).Where(u => !u.IsDeleted))
        {
            user.EraseForStandArchive(now, generation);
            var result = await users.UpdateAsync(user).ConfigureAwait(false);
            if (!result.Succeeded)
                throw new InvalidOperationException("stand.account_not_archived");
            accounts++;
        }

        return (spaces, accounts);
    }

    internal static string TombstoneSlug(string generation, string slug) => $"old-{generation}-{slug}";

    internal static string TombstoneUserName(string generation, Guid id) => $"old-{generation}-{id:N}";
}

internal sealed record StandResetResult(string State, string Generation, int ArchivedSpaces, int ArchivedAccounts, IReadOnlyList<string> Seeded);
