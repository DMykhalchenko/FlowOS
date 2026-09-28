// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
/// <b>It must never take the site down.</b> The caller runs it inside a try/catch for the same reason the
/// legal-document seed next to it does: the flag stays set until a separate owner action removes it, so
/// every restart in that window re-runs the whole sequence, and a transient database or media failure
/// would otherwise turn one bad minute into a crash-loop on flowos.in.ua. A failure here leaves the studio
/// unprovisioned and says so in the log; it does not leave the platform unreachable. Verify by the EFFECT
/// — /s/syntez and /practitioners — never by the absence of an error.
/// </para>
/// <para>
/// Every step is re-runnable, so a container that fails mid-way finishes the job on its next boot rather
/// than half-building a studio nobody can repair. One step cannot be: the host-facet activation is an
/// append-only EVENT with no by-actor query to read (see <see cref="ActivateHostFacetAsync"/>), so it is
/// create-only and runs as early as possible, before anything that could abort ahead of it. The host
/// ACCOUNT is not created here either: it must already exist, registered through the product's own front
/// door, so that no password is ever written in this repository and its owner sets her own through the
/// reset flow.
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

        // Adopting a tenant means writing this studio's address, phone, booking gate, logo and three
        // published storefront pages into it. `ReserveStudioSlugAsync` slugifies the registrant's display
        // name, so a real person named "Syntez" registering a studio owns this slug legitimately — and
        // adopting THAT would rewrite a stranger's public presence. `AdoptLegacySlugAsync` already refuses
        // on exactly this test; the same refusal belongs here.
        if (existing is not null && existing.Name != SyntezStudioFacts.TenantName)
        {
            throw new InvalidOperationException(
                $"syntez.provision_slug_taken (a tenant named '{existing.Name}' already holds the slug "
              + $"'{SyntezStudioFacts.Slug}' — refusing to overwrite a studio this provisioner did not create)");
        }

        // Checked BEFORE either branch, because `FlowOSUser.AssignTenant` throws `user.tenant_already_assigned`
        // on a non-null TenantId and the opaque domain error would replace this explanation. The create-only
        // placement of this guard was a real hole: a re-run against a repointed host email reached
        // AttachHostAsync and died with the wrong message.
        var targetTenantId = existing?.Id;
        if (host.TenantId is { } owned && owned != targetTenantId)
        {
            throw new InvalidOperationException(
                $"syntez.provision_host_owns_another_tenant ('{hostEmail}' already hosts tenant '{owned}'; "
              + "provision the studio onto an account that hosts none)");
        }

        TenantId tenantId;
        if (existing is not null)
        {
            tenantId = existing.Id;
            logger.LogInformation(
                "Syntez provisioning: tenant '{Slug}' already exists; topping up its facts only.",
                SyntezStudioFacts.Slug);
        }
        else
        {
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

            // FIRST, before anything that can abort ahead of it — this is the one step no later run can
            // repair. See ActivateHostFacetAsync.
            await ActivateHostFacetAsync(services, new PlatformActorId(host.Id), cancellationToken).ConfigureAwait(false);
        }

        var facts = services.GetRequiredService<IOptions<ReferenceTenantOptions>>().Value;

        var hostActorId = await AttachHostAsync(services, users, host, tenantId, cancellationToken).ConfigureAwait(false);
        await EnsurePractitionerAsync(services, hostActorId, facts, cancellationToken).ConfigureAwait(false);
        await EnsureStudioInstructorAsync(services, tenantId, hostActorId, facts, cancellationToken).ConfigureAwait(false);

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

    // Create-only by necessity, not by choice. A host-facet activation is an append-only EVENT (RES-005 —
    // the session reference participants confirm against), not a state flag: there is no "already
    // activated" to read, and IHostFacetRepository exposes no by-actor query, so calling it on every boot
    // would silently accumulate one row per restart. Nothing reads these rows today, so a missed one has no
    // consumer — which is why this is an acceptable exception to the re-runnable rule rather than a reason
    // to widen a module's query surface. It runs at the earliest possible point so the window in which it
    // can be missed is two statements wide.
    private static Task ActivateHostFacetAsync(
        IServiceProvider services, PlatformActorId hostActorId, CancellationToken cancellationToken)
        => services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken);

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
        await GrantRolesAndInvalidateStaleSessionsAsync(
            users, roles, host, [FlowOSRoles.Teacher, FlowOSRoles.Host]).ConfigureAwait(false);

        // Provisioning a studio is choosing to be its host (#2777): without this the account signs in and
        // is handed the STUDENT shell, and the creator half of the app has no door. Only when the person
        // has never chosen — the facet is a REMEMBERED CHOICE, and re-asserting it on every boot while the
        // flag is still set would put her back in the Host shell after she deliberately switched to see the
        // student view (#3721's rule, one file over).
        if (host.ActiveFacetRole is null)
        {
            host.SetActiveFacet(FlowOSRoles.Host);
            ThrowIfFailed(await users.UpdateAsync(host).ConfigureAwait(false), "set host facet");
        }

        var claims = await users.GetClaimsAsync(host).ConfigureAwait(false);
        if (!claims.Any(c => c.Type == AccountEndpoints.StudioNameClaimType))
        {
            ThrowIfFailed(
                await users.AddClaimAsync(host, new Claim(AccountEndpoints.StudioNameClaimType, SyntezStudioFacts.TenantName))
                    .ConfigureAwait(false),
                "studio name claim");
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

    // #6496 — a role granted through UserManager here never reaches an ALREADY-SIGNED-IN session:
    // ASP.NET Identity bakes role claims into the auth cookie at sign-in and never re-reads them, so an
    // open circuit/cookie that predates this grant keeps failing [Authorize(Policy=PractitionerOrHost)]
    // with a genuine 403 — reproduced live (#6496) by granting Teacher to an already-signed-in account
    // and hitting /admin/schedule/new on the unchanged cookie. Unlike the user-driven "become a teacher"
    // door (AccountEndpoints.HandleActivateTeacher), this runs at boot with no HttpContext to
    // RefreshSignInAsync against, so there is no session to hand fresh claims to directly. Rotating the
    // security stamp is the mechanism this codebase already uses to end a stale session
    // (FlowOSRevalidatingAuthenticationStateProvider, DEC-141 §6): the next circuit check or HTTP request
    // fails the stamp comparison and the person is sent back to sign in, this time picking up the new
    // role instead of hitting an inexplicable 403. Only when a role was actually newly granted — an
    // idempotent boot with nothing to add must not log the host out. `internal` (not `private`) so this
    // can be exercised directly by FlowOS.Tests.Integration.Web without dragging in the whole studio
    // provisioning pipeline (tenant/practitioner/trust-ledger) this method's caller also runs.
    internal static async Task<bool> GrantRolesAndInvalidateStaleSessionsAsync(
        UserManager<FlowOSUser> users, RoleManager<FlowOSRole> roles, FlowOSUser host, IReadOnlyList<string> requiredRoles)
    {
        var grantedNewRole = false;
        foreach (var role in requiredRoles)
        {
            if (!await roles.RoleExistsAsync(role).ConfigureAwait(false))
                await roles.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false);
            if (!await users.IsInRoleAsync(host, role).ConfigureAwait(false))
            {
                ThrowIfFailed(await users.AddToRoleAsync(host, role).ConfigureAwait(false), $"grant {role}");
                grantedNewRole = true;
            }
        }

        if (grantedNewRole)
            ThrowIfFailed(await users.UpdateSecurityStampAsync(host).ConfigureAwait(false), "rotate security stamp after role grant");

        return grantedNewRole;
    }

    // The practitioner profile carries the DISPLAY NAME the public sees — the account itself has only an
    // email. Each of the three steps is guarded by its own state rather than by "does a profile exist":
    // both `AddDiscipline` and `Activate` throw on a repeat, so an early return on the profile alone would
    // strand a profile created just before a failure — no discipline, never activated, and no later run
    // able to notice. The display name stays create-only: no rename command exists on this aggregate.
    private static async Task EnsurePractitionerAsync(
        IServiceProvider services, PlatformActorId hostActorId, ReferenceTenantOptions facts, CancellationToken cancellationToken)
    {
        var hostName = ReferenceTenantOptions.Required(facts.HostName, "HostName");
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var profile = await profiles.FindByActorAsync(hostActorId, cancellationToken).ConfigureAwait(false);

        var profileId = profile is not null
            ? profile.Id
            : new PractitionerProfileId(
                (await services.GetRequiredService<CreatePractitionerProfileHandler>()
                    .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, hostName), cancellationToken)
                    .ConfigureAwait(false)).Id);

        if (profile is null || !profile.Disciplines.Any(d => d.Name == SyntezStudioFacts.PractitionerDiscipline))
        {
            await services.GetRequiredService<AddDisciplineHandler>()
                .HandleAsync(
                    new AddDisciplineCommand(
                        profileId, SyntezStudioFacts.PractitionerDiscipline, SyntezStudioFacts.PractitionerDisciplineCategory),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        // Activate() refuses anything but Draft, so this is the state to read — not "did we just create it".
        var current = await profiles.FindByActorAsync(hostActorId, cancellationToken).ConfigureAwait(false);
        if (current is { Status: PractitionerStatus.Draft })
        {
            await services.GetRequiredService<ActivatePractitionerProfileHandler>()
                .HandleAsync(new ActivatePractitionerProfileCommand(profileId), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // Create and link are two SaveChanges with no uniqueness constraint between them, so keying idempotency
    // off the LINK alone would create a second «the studio's founder» after a failure in between. Match the
    // roster entry by name as well, and link whichever one is found.
    private static async Task EnsureStudioInstructorAsync(
        IServiceProvider services, TenantId tenantId, PlatformActorId hostActorId, ReferenceTenantOptions facts,
        CancellationToken cancellationToken)
    {
        var hostName = ReferenceTenantOptions.Required(facts.HostName, "HostName");
        var instructors = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);

        if (instructors.Any(i => i.LinkedActorId == hostActorId))
            return;

        var orphan = instructors.FirstOrDefault(
            i => i.DisplayName == hostName && i.LinkedActorId is null);

        var instructorId = orphan is not null
            ? orphan.Id
            : new StudioInstructorId(
                (await services.GetRequiredService<CreateStudioInstructorHandler>()
                    .HandleAsync(new CreateStudioInstructorCommand(tenantId, hostName), cancellationToken)
                    .ConfigureAwait(false)).Id);

        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, instructorId, hostActorId), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"syntez.provision_failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
