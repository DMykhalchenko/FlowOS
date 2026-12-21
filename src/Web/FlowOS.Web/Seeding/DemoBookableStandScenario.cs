// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #3667 — A STAND THAT CANNOT AGE.
//
// Measured on staging 2026-08-06, with controls: `scheduling.schedule_slots` held 5 rows, every one of
// them in the PAST (2026-08-01 … 08-05), zero upcoming, on the 6th. Controls: `platform.tenants` = 1 and
// `AspNetUsers` = 4, so the queries ran and the zero was real. No client path could be walked at all —
// there was nothing to book — and the payment-resume path of #3637, which only exists on an UPCOMING
// PAID class, was unreachable in principle.
//
// The cause is structural, not an oversight. The reference seed deliberately creates no schedule
// (#3356's ruling, and it is the right ruling: «Синтез»'s schedule is authored by its owner, or we never
// learn whether she can). Those five slots were added by hand and simply aged out. So the stand goes
// empty EVERY FEW DAYS, silently — and an empty stand is indistinguishable from broken booking, which is
// what makes it expensive: whoever comes to check goes hunting for a defect that does not exist.
//
// Two boundaries this scenario is built around:
//
// 1. NOTHING IS SEEDED INTO «Синтез». It is the reference of TRUTH — a real studio opening to real people
//    on 15.08 — and a throwaway class in its schedule breaks that twice over: the schedule shows a class
//    that will not happen, and we lose the one tenant of which everything can be said to be true. Demo
//    tenants exist for exactly this, so the stand is its own tenant and «Синтез» is untouched.
//
// 2. THE SLOTS ARE TOPPED UP ON EVERY RUN, NOT SEEDED ONCE. Every sibling demo scenario early-returns on
//    an existing tenant, which is what let the hand-made slots age with nothing noticing. Identity
//    (tenant / host / student / space / instructor / payment setup) is still create-once — re-creating a
//    user throws — but the schedule half re-runs unconditionally and refills whatever the passage of time
//    removed. Offsets are relative to TODAY, so there is no absolute date anywhere that can go stale.
internal sealed class DemoBookableStandScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-stand";
    private const string StudioName = "Демо-стенд · перевірка бронювання";
    public const string HostEmail = "stand.host@demo.flowos.ua";
    public const string StudentEmail = "stand.student@demo.flowos.ua";
    // #5849 — a third identity, deliberately never a membership holder and never linked as the
    // instructor. stand.student picked up an active membership through an earlier manual walkthrough
    // (SKILL.md documents the drift) and stand.host IS the instructor for every seeded class, so
    // neither can reach the real pay-online picker any more — every booking short-circuits to either
    // "your membership covers this" or "you teach this class". This account exists only to book and
    // pay, so the checkout half of this scenario stays reachable by a guaranteed identity rather than
    // depending on someone's personal login.
    public const string PayerEmail = "stand.payer@demo.flowos.ua";
    public const string DemoPassword = "Demo!Stand#2026";

    private const string Discipline = "Hatha";
    private const string InstructorName = "Демо Викладач";

    // Priced, because an unpaid class cannot exercise the half of the product this stand exists for: the
    // prepay choice, the LiqPay checkout, and #3637's resume of an unpaid reservation all switch on a
    // price being there. 350 ₴.
    private const long PriceKopecks = 35_000;
    private const int Capacity = 12;

    // Whole days ahead of TODAY (studio time), 18:00 local. Deliberately several, spread over a week: one
    // upcoming class is one cancel away from an empty stand again, and a walk-through wants a class it can
    // book and a second it can leave alone.
    private static readonly int[] DayOffsets = [1, 2, 3, 5, 7];
    private const int StartHourLocal = 18;

    public string Name => "demo-bookable-stand";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var tenant = await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false);

        var tenantId = tenant is null
            ? await ProvisionAsync(services, cancellationToken).ConfigureAwait(false)
            : new TenantId(tenant.Id.Value);

        await TopUpScheduleAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpPaymentCredentialAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpTrialPolicyAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpPayerAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await TopUpTeacherProfileAsync(services, cancellationToken).ConfigureAwait(false);
    }

    // #11392 — the teacher's public page is what the «›» of the class sheet leads to; see DemoTeacherProfile. Unconditional, like the top-ups above, so an existing stand gets it too.
    private static async Task TopUpTeacherProfileAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var host = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(HostEmail).ConfigureAwait(false);
        if (host is not null)
            await DemoTeacherProfile.EnsureActiveAsync(services, new PlatformActorId(host.Id), Discipline, "Yoga", cancellationToken).ConfigureAwait(false);
    }

    // #5849 — unconditional, like the three top-ups above and for the same reason: ProvisionAsync's
    // creation of `payer` is create-once and never reaches the staging tenant this scenario seeded
    // before this identity existed. Checked by email rather than relying on IdentityResult's duplicate
    // failure, so a re-run is a clean no-op rather than a caught-and-ignored exception.
    private static async Task TopUpPayerAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var payer = await userManager.FindByEmailAsync(PayerEmail).ConfigureAwait(false);
        if (payer is not null)
            return;

        payer = FlowOSUser.CreatePlatformUser(SeedPhones.For(PayerEmail), PayerEmail);
        payer.EmailConfirmed = true;
        payer.PhoneNumberConfirmed = SeedPhones.IsSynthetic(payer.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(payer, DemoPassword).ConfigureAwait(false), "stand payer");

        await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(payer.Id), PayerEmail), cancellationToken)
            .ConfigureAwait(false);
    }

    // #5508 — unconditional, like the credential top-up above and for the same reason (#3881/#3906):
    // `ProvisionAsync` is create-once and never re-runs against the staging tenant this scenario already
    // seeded before this policy existed. `SetTrialClassPolicyHandler` upserts, so calling it every boot is
    // safe and is the only way this reaches a tenant that already exists. Discounted, not Free: the stand
    // exercises the LiqPay/prepay half of the product (see PriceKopecks above), and a discounted trial is
    // the one mode that still walks a visitor through a real (placeholder) checkout rather than skipping
    // payment entirely.
    private static Task TopUpTrialPolicyAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
        => services.GetRequiredService<SetTrialClassPolicyHandler>()
            .HandleAsync(new SetTrialClassPolicyCommand(tenantId, Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 15_000), cancellationToken);

    // The public key this seed wrote before #3881. Named so the top-up below can recognise exactly what it
    // is replacing and nothing else.
    private const string RetiredPublicKey = "sandbox_demo_stand_public_key";

    // #3881/#3906 — the credential is topped up on EVERY run, like the schedule above and for the same
    // reason the reference seed learned three times (#3653/#3721/#3724): `SeedPaymentsAsync` lives in the
    // create-once half, so a credential CHANGED there reaches only databases that do not have this tenant
    // yet — and the tenant the bug was reported on is the one on staging, which does. The rotation path
    // itself is `DemoPlaceholderCredential`, which documents why neither payment-provider handler can do
    // it (#3906: one refuses an already-Connected row, the other refuses while a Pending payment exists —
    // and this tenant has both conditions, by construction).
    private static Task TopUpPaymentCredentialAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
        => DemoPlaceholderCredential.ReplaceRetiredAsync(
            services, tenantId, RetiredPublicKey, "demo_stand", cancellationToken);

    // The create-once half. Everything here throws on a second run (Identity refuses a duplicate user), so
    // it is reached only when the tenant does not exist yet.
    private static async Task<TenantId> ProvisionAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, StudioName, TenantSlug, cancellationToken, [Discipline]).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        host.PhoneNumberConfirmed = SeedPhones.IsSynthetic(host.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "stand host");

        foreach (var role in new[] { FlowOSRoles.Host, FlowOSRoles.Teacher })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false);
            await userManager.AddToRoleAsync(host, role).ConfigureAwait(false);
        }

        // The throwaway student the DoD asks for: a real, signable-in account whose bookings and payments
        // nobody minds losing. Kept separate from the host so a walk-through can be two actors.
        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        student.PhoneNumberConfirmed = SeedPhones.IsSynthetic(student.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "stand student");

        // DEC-032/ADR-0016 — a booking names a CRM client, never a raw actor, so the student is linked
        // through the same handler the public book endpoint uses and the booking page resolves the same
        // client the stand was seeded with.
        await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), StudentEmail), cancellationToken)
            .ConfigureAwait(false);

        // #5849 — the payer identity is created by TopUpPayerAsync below, which SeedAsync always runs
        // after this method returns (new tenant or existing one alike) — see its own comment for why.

        var hostActorId = new PlatformActorId(host.Id);
        var profile = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, InstructorName), cancellationToken)
            .ConfigureAwait(false);
        // The classes below take their discipline from this list (#13243); DemoTeacherProfile adds it only after them.
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profile.Id), Discipline, "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        var instructor = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, InstructorName), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(instructor.Id), hostActorId), cancellationToken)
            .ConfigureAwait(false);

        await SeedPaymentsAsync(services, tenantId, host.Id, cancellationToken).ConfigureAwait(false);

        return tenantId;
    }

    // The re-runnable half, and the whole point of the scenario. Each offset is filled only if that exact
    // instant has no slot yet — which makes a re-run idempotent AND self-refreshing, and avoids the
    // double-booked-space refusal a blind re-create would hit (`CreateScheduleSlotHandler` refuses a space
    // already taken at that time, #3352).
    private static async Task TopUpScheduleAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var studioTime = services.GetRequiredService<StudioTime>();
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        var openBooking = services.GetRequiredService<OpenSlotForBookingHandler>();

        // Read the roster rather than carrying an id from the provisioning half — this method also runs on
        // an EXISTING tenant, where that half never executed. A class without an instructor is filtered out
        // of both feeds (`.Where(x => x.InstructorId.HasValue)`), which would leave slots that exist in the
        // database, are visible on the public storefront, and are missing everywhere a host or student
        // would look for them — an emptiness even harder to read than the one this scenario is fixing.
        var instructorId = (await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .Select(i => (StudioInstructorId?)i.Id)
            .FirstOrDefault();

        var today = studioTime.Today;

        foreach (var offset in DayOffsets)
        {
            var startUtc = studioTime.StartOfDay(today.AddDays(offset)).AddHours(StartHourLocal);
            var endUtc = startUtc.AddHours(1);

            var existing = await slots
                .GetInWindowAsync(tenantId, startUtc, startUtc.AddMinutes(1), cancellationToken)
                .ConfigureAwait(false);
            if (existing.Count > 0)
                continue;

            var slot = await create
                .HandleAsync(
                    new CreateScheduleSlotCommand(
                        tenantId, "Хатха-йога · демо", startUtc, endUtc, Capacity, Discipline,
                        InstructorId: instructorId,
                        PriceKopecks: PriceKopecks),
                    cancellationToken)
                .ConfigureAwait(false);

            await openBooking
                .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // What a bookable class needs beyond a price: a timing policy that OFFERS prepay, and a provider that
    // can generate a checkout. Optional rather than Required so both branches of the fork stay walkable —
    // Required would erase pay-at-studio from the stand entirely.
    private static async Task SeedPaymentsAsync(
        IServiceProvider services, TenantId tenantId, Guid hostUserId, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Optional), cancellationToken)
            .ConfigureAwait(false);

        // #3881 — a DECLARED placeholder, not a plausible-looking key. This tenant is publicly listable
        // like any other, so a real visitor reaches its checkout: with the previous `sandbox_demo_stand_*`
        // strings the form generated and posted, and LiqPay answered with a raw `public_key_not_found`
        // page on its own domain. The prefix is what `GenerateLiqPayCheckoutHandler` refuses on, so the
        // visitor now gets an honest in-app message instead of leaving FlowOS. The connection itself stays:
        // the pay path must still be REACHABLE here, or the demo stops covering it at all. Packed the way
        // the settings UI packs it (#3392) — a bare private key decodes as the legacy shape with an empty
        // PublicKey, which reads as a studio that never connected a provider (#3668).
        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    ConnectionOwner.Studio(tenantId),
                    PaymentProvider.LiqPay,
                    LiqPayCredential.Placeholder("demo_stand").Encode(),
                    new PayoutDestination("IBAN •• 0000 · Демо-стенд", "ФОП Демо-стенд"),
                    hostUserId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
