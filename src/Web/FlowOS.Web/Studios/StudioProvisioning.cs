// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Studios;

// THE ONE DOOR A STUDIO COMES INTO EXISTENCE THROUGH (#2603).
//
// A studio must have a space. `CreateScheduleSlotHandler` refuses to place a class in a studio with
// none — "a class nobody can find their way to is not a class" — and its own comment asserted the rule
// was safe because "a studio always has at least one (created with it, #2534)".
//
// That was not an invariant. It was a habit of ONE code path: the registration endpoint created the
// tenant and then created its default space, and nothing made any other path do the same. The demo seed
// built its studios straight from `Tenant.Create` and walked past the habit — so every demo studio had
// no space, every slot it tried to open threw `schedule.studio_has_no_space`, and SIX of the ten demo
// scenarios died at seed time. The app still started green, the build stayed green, and the only
// environment anyone actually looks at had no schedule in it at all.
//
// A rule enforced by one caller is not enforced. So both callers now come through here: the tenant and
// its space are laid together, or not at all.
//
// (The deeper fix is for the domain itself to refuse a studio without a space — a studio-creation
// aggregate rather than a tenant row plus a convention. That is a bigger change than the bug warrants
// and is not in scope here; this at least makes the two doors one.)
internal static class StudioProvisioning
{
    // A studio IS a space until its owner says otherwise, so it starts with one. It declares no
    // disciplines: empty means "no opinion", never "welcomes nothing" (#2530).
    internal const string DefaultSpaceName = "Простір студії";
    internal const int DefaultSpaceCapacity = 20;

    // spaceName/spaceCapacity default to the anonymous space every other door still gets (registration,
    // Google/Facebook sign-up, the demo seed). Only the host onboarding wizard (#2564) passes the real
    // values the host typed for their first space, instead of them discovering "Простір студії" later.
    //
    // #4299 — creatorEmail seeds BillingContactEmail so a fiscal receipt has somewhere to go without the
    // host visiting settings first. A sensible default, not an invariant: an email Identity accepted but
    // Email.TryCreate rejects (rare shape mismatch) just leaves the field null, same as any studio that
    // never sets one (Tenant.cs's own comment on the field — absent is a legitimate, common state).
    internal static async Task<HallId> CreateStudioAsync(
        ITenantRepository tenants,
        CreateHallHandler halls,
        TenantId tenantId,
        string studioName,
        string slug,
        CancellationToken cancellationToken,
        string? spaceName = null,
        int? spaceCapacity = null,
        string? creatorEmail = null)
    {
        var tenant = Tenant.Create(tenantId, studioName, slug);
        if (Email.TryCreate(creatorEmail, out var billingContactEmail))
            tenant.SetBillingContactEmail(billingContactEmail.Value);

        await tenants.AddAsync(tenant, cancellationToken).ConfigureAwait(false);
        await tenants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return await halls.HandleAsync(
            new CreateHallCommand(
                tenantId,
                string.IsNullOrWhiteSpace(spaceName) ? DefaultSpaceName : spaceName.Trim(),
                spaceCapacity is > 0 ? spaceCapacity.Value : DefaultSpaceCapacity,
                Equipment: null,
                PhotoUrl: null),
            cancellationToken).ConfigureAwait(false);
    }

    // A seeded studio declares this much, so its host can get past the onboarding gate. Any name here
    // must exist in the discipline taxonomy — SetDisciplinesWelcomedHandler validates and would
    // otherwise drop it silently, putting the gate straight back.
    private static readonly string[] SeedDisciplinesWelcomed = ["Hatha"];

    // Convenience for the seed scenarios, which hold an IServiceProvider rather than the two collaborators.
    //
    // #3115 — this overload ALSO declares the studio's disciplines at the TENANT level, which the
    // registration overload above deliberately does not. The admin disciplines gate reads
    // place_characteristics (AdminDisciplineGateState → GetDisciplinesWelcomedAsync), not the space's
    // DisciplinesWelcomed, so without this row every seeded host is redirected to
    // /admin/settings/disciplines on every /admin/* route and no admin surface is reachable at all.
    //
    // The two doors differ ON PURPOSE, and the difference is the whole point: a REAL studio that has
    // declared nothing SHOULD meet the gate — that is onboarding working. A SEEDED studio exists to be
    // walked through, so it arrives having declared something. Putting this in the shared body would
    // have quietly disabled onboarding for real registrations.
    //
    // #2866 found and fixed exactly this defect for ReferenceSyntezScenario alone, which left the nine
    // scenarios that come through here still broken — the same shape as the comment at the top of this
    // file: a rule enforced by one caller is not enforced. Nothing failed, because the gate is correct
    // behaviour for a studio that declared nothing, so it read as the product working.
    internal static async Task CreateStudioAsync(
        IServiceProvider services,
        TenantId tenantId,
        string studioName,
        string slug,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? disciplinesWelcomed = null)
    {
        await CreateStudioAsync(
            services.GetRequiredService<ITenantRepository>(),
            services.GetRequiredService<CreateHallHandler>(),
            tenantId,
            studioName,
            slug,
            cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(
                new SetDisciplinesWelcomedCommand(
                    tenantId,
                    disciplinesWelcomed is { Count: > 0 } ? disciplinesWelcomed : SeedDisciplinesWelcomed,
                    "seed"),
                cancellationToken)
            .ConfigureAwait(false);
    }
}
