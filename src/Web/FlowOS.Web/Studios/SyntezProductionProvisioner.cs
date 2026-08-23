// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Studios;

/// <summary>
/// Lays down the «Синтез» studio on PRODUCTION, once, behind an explicit flag (#4328).
/// </summary>
/// <remarks>
/// <para>
/// The owner's ruling of 2026-08-23 was to recreate the studio fresh on production rather than restore its
/// rows from staging's Postgres — no cross-environment ids, no media references pointing at another
/// instance's blob store. What that ruling could not know is that the product has no door for three of the
/// facts it needs: registration derives a studio's NAME and SLUG from the account's email and offers no
/// rename, and <c>SetTenantBookingGateHandler</c> has exactly one caller in the whole application — the
/// staging seed. /admin/settings edits the logo, address, phone, time zone and Google profile, and nothing
/// else. So "re-enter it by hand" was not available; this is the hand.
/// </para>
/// <para>
/// It is NOT seeding, and it deliberately does not travel through <c>SeedRunner</c>: that runner throws in
/// Production on purpose, and the guard is right — synthetic data must never reach real tenants. This
/// writes ONE studio, the real one, from facts read off the environment it is being copied from, and it
/// runs only when someone sets <see cref="EnableEnvVar"/> for one deploy and takes it away again.
/// </para>
/// <para>
/// Every step is idempotent, so a container that restarts mid-way finishes the job on its next boot rather
/// than half-building a studio nobody can repair. The host ACCOUNT is not created here: it must already
/// exist, registered through the product's own front door, so that no password is ever written in this
/// repository and the account's owner sets her own through the reset flow.
/// </para>
/// </remarks>
internal static class SyntezProductionProvisioner
{
    /// <summary>Set to <c>1</c>/<c>true</c> for the one deploy that provisions the studio.</summary>
    internal const string EnableEnvVar = "FLOWOS_PROVISION_SYNTEZ";

    /// <summary>The host account's email. It must already exist as a registered account.</summary>
    internal const string HostEmailEnvVar = "FLOWOS_PROVISION_SYNTEZ_HOST_EMAIL";

    internal static bool IsEnabled(string? flag) =>
        flag?.Trim().ToLowerInvariant() is "1" or "true" or "yes";

    internal static async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(SyntezProductionProvisioner));

        if (!IsEnabled(Environment.GetEnvironmentVariable(EnableEnvVar)))
            return;

        var hostEmail = Environment.GetEnvironmentVariable(HostEmailEnvVar)?.Trim();
        if (string.IsNullOrWhiteSpace(hostEmail))
        {
            // Loud, not silent: a flag that is on and cannot act is a deploy that looks provisioned and is
            // not — the failure shape flowos-ops#1085 exists to stop.
            throw new InvalidOperationException(
                $"syntez.provision_missing_host_email ({EnableEnvVar} is on but {HostEmailEnvVar} is unset)");
        }

        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await users.FindByEmailAsync(hostEmail).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"syntez.provision_host_not_found (no account for '{hostEmail}' — register it through "
              + "/account/register first; this provisioner never creates an account or sets a password)");

        var tenants = services.GetRequiredService<ITenantRepository>();
        var existing = await tenants.FindBySlugAsync(SyntezStudioFacts.Slug, cancellationToken).ConfigureAwait(false);

        TenantId tenantId;
        var createdTenant = existing is null;
        if (existing is not null)
        {
            tenantId = existing.Id;
            logger.LogInformation(
                "Syntez provisioning: tenant '{Slug}' already exists; topping up its facts only.",
                SyntezStudioFacts.Slug);
        }
        else
        {
            if (host.TenantId is { } owned)
            {
                // The account already hosts a DIFFERENT studio. Assigning it a second tenant would strand
                // the first one — no account left holding it, and no product path to reach it again.
                throw new InvalidOperationException(
                    $"syntez.provision_host_owns_another_tenant ('{hostEmail}' already hosts tenant "
                  + $"'{owned}'; provision the studio onto an account that hosts none)");
            }

            tenantId = TenantId.New();
            await StudioProvisioning.CreateStudioAsync(
                tenants,
                services.GetRequiredService<CreateHallHandler>(),
                tenantId,
                SyntezStudioFacts.TenantName,
                SyntezStudioFacts.Slug,
                cancellationToken,
                spaceName: SyntezStudioFacts.HallName,
                spaceCapacity: SyntezStudioFacts.HallCapacity,
                creatorEmail: hostEmail).ConfigureAwait(false);

            logger.LogInformation("Syntez provisioning: created tenant '{Slug}' ({TenantId}).", SyntezStudioFacts.Slug, tenantId);
        }

        var hostActorId = await AttachHostAsync(services, users, host, tenantId, cancellationToken).ConfigureAwait(false);

        // Create-only, unlike everything else here, and for a reason that is about the aggregate rather than
        // about cost: a host-facet activation is an append-only EVENT (RES-005 — the session reference
        // participants confirm against), not a state flag, so there is no "already activated" to read and
        // IHostFacetRepository offers no by-actor query. Calling it on every boot silently accumulates one
        // more row each time — the quieter half of the same defect the trust ledger announced by crashing.
        if (createdTenant)
        {
            await services.GetRequiredService<ActivateHostFacetForEventHandler>()
                .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
                .ConfigureAwait(false);
        }

        await EnsurePractitionerAsync(services, hostActorId, cancellationToken).ConfigureAwait(false);
        await EnsureStudioInstructorAsync(services, tenantId, hostActorId, cancellationToken).ConfigureAwait(false);

        // No hall photo and no avatar: the committed ones are DEMO imagery cycled across seeded studios
        // (SeedImages' own comment), and a public page that shows a stranger's room or a stock portrait
        // captioned with a real teacher's name is worse than an empty slot. The studio MARK is different —
        // it is this studio's own asset (#4094) — and the composition uploads it.
        await SyntezStudioComposition.ApplyAsync(services, tenantId, hostActorId, hallPhotoFactory: null, cancellationToken)
            .ConfigureAwait(false);

        logger.LogInformation(
            "Syntez provisioning: complete for tenant '{Slug}' ({TenantId}), host '{Email}'.",
            SyntezStudioFacts.Slug, tenantId, hostEmail);
    }

    private static async Task<PlatformActorId> AttachHostAsync(
        IServiceProvider services,
        UserManager<FlowOSUser> users,
        FlowOSUser host,
        TenantId tenantId,
        CancellationToken cancellationToken)
    {
        if (host.TenantId != tenantId)
        {
            host.AssignTenant(tenantId);
            ThrowIfFailed(await users.UpdateAsync(host).ConfigureAwait(false), "assign tenant");
        }

        var roles = services.GetRequiredService<RoleManager<FlowOSRole>>();
        foreach (var role in new[] { FlowOSRoles.Teacher, FlowOSRoles.Host })
        {
            if (!await roles.RoleExistsAsync(role).ConfigureAwait(false))
                await roles.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false);
            if (!await users.IsInRoleAsync(host, role).ConfigureAwait(false))
                ThrowIfFailed(await users.AddToRoleAsync(host, role).ConfigureAwait(false), $"grant {role}");
        }

        // Provisioning a studio is choosing to be its host (#2777): without this the account signs in and
        // is handed the STUDENT shell, and the creator half of the app has no door.
        if (host.ActiveFacetRole != FlowOSRoles.Host)
        {
            host.SetActiveFacet(FlowOSRoles.Host);
            ThrowIfFailed(await users.UpdateAsync(host).ConfigureAwait(false), "set host facet");
        }

        var claims = await users.GetClaimsAsync(host).ConfigureAwait(false);
        if (!claims.Any(c => c.Type == AccountEndpoints.StudioNameClaimType))
        {
            await users.AddClaimAsync(host, new Claim(AccountEndpoints.StudioNameClaimType, SyntezStudioFacts.TenantName))
                .ConfigureAwait(false);
        }

        var hostActorId = new PlatformActorId(host.Id);

        // Guarded, not attempted-and-caught: OpenTrustLedgerHandler THROWS trust.ledger_already_exists on a
        // second call, and an unguarded call here took the whole application down on its second boot — the
        // provisioning flag stays set for a deploy, so "run once" is a wish, not a fact. Caught by booting
        // the container twice, not by reading the handler.
        if (await services.GetRequiredService<ITrustLedgerRepository>()
                .FindByActorAsync(hostActorId, cancellationToken).ConfigureAwait(false) is null)
        {
            await services.GetRequiredService<OpenTrustLedgerHandler>()
                .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken).ConfigureAwait(false);
        }

        return hostActorId;
    }

    // The practitioner profile carries the DISPLAY NAME the public sees — the account itself has only an
    // email. Create-only: neither the profile nor the studio instructor exposes a rename, so there is no
    // top-up to write, and re-creating one would throw rather than converge.
    private static async Task EnsurePractitionerAsync(
        IServiceProvider services, PlatformActorId hostActorId, CancellationToken cancellationToken)
    {
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        if (await profiles.FindByActorAsync(hostActorId, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var profile = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, SyntezStudioFacts.HostName), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profile.Id), "Hatha", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profile.Id)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task EnsureStudioInstructorAsync(
        IServiceProvider services, TenantId tenantId, PlatformActorId hostActorId, CancellationToken cancellationToken)
    {
        var instructors = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (instructors.Any(i => i.LinkedActorId == hostActorId))
            return;

        var created = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, SyntezStudioFacts.HostName), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(
                new LinkInstructorActorCommand(tenantId, new StudioInstructorId(created.Id), hostActorId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"syntez.provision_failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
