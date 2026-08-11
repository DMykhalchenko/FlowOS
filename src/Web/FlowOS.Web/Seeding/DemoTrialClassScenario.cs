using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S10 — Перше заняття безкоштовно (#3294)
//
// The free-trial feature shipped whole (#3238: TenantTrialPolicy + Booking.IsTrial + per-discipline
// eligibility + the student-facing badge on EventDetail #3259 and the public BookingPage #3269) and the
// demo profile could not reach a single part of it. Not one condition was met: zero rows in
// payments.tenant_trial_policies, every scheduling.schedule_slots.price_kopecks null, and no LiqPay
// connection on any demo tenant.
//
// TrialEligibilityLookup returns None unless ALL FOUR hold at once — priced slot, known discipline,
// policy Enabled, mode Free — so a fixture that seeds three of them renders exactly the same page as one
// that seeds none: no badge, no explanation, nothing to distinguish "feature is broken" from "fixture is
// incomplete". That is why they are seeded together here rather than sprinkled across the other demo
// scenarios.
//
// TWO STUDENTS, and the second one is the point. The newcomer sees the badge; the returning student, who
// differs in exactly one fact (a confirmed booking in the SAME discipline), must not. Without the control
// a policy change that offered every student a free trial forever would render the newcomer's badge
// correctly and look right — the badge appearing proves nothing on its own, only the pair does.
//
// Idempotent: skips entirely if the demo-s10 tenant already exists.
internal sealed class DemoTrialClassScenario : ISeedScenario
{
    private const string TenantSlug = "demo-s10";
    public const string HostEmail = "s10.host@demo.flowos.ua";
    public const string NewcomerStudentEmail = "s10.student.newcomer@demo.flowos.ua";
    public const string ReturningStudentEmail = "s10.student.returning@demo.flowos.ua";
    public const string DemoPassword = "Demo!S10#2026";

    // The one discipline the seeded studio declares (StudioProvisioning.SeedDisciplinesWelcomed), so both
    // slots below are discoverable and the per-discipline eligibility rule has something to compare.
    private const string Discipline = "Hatha";
    private const long PriceKopecks = 35_000;

    public string Name => "demo-trial-class";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            // #3881 — the ONE thing this create-once scenario still does on an existing tenant. Its
            // credential was changed by that issue, and a change inside the early-return above reaches only
            // databases that never had this tenant — i.e. not the ones where the bug was seen. Replaces
            // ONLY the string this seed itself wrote, so real sandbox keys connected by hand survive.
            await TopUpPaymentCredentialAsync(services, new TenantId(existing.Id.Value), cancellationToken).ConfigureAwait(false);
            return;
        }

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S10 — Перше безкоштовне", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = await CreateTenantUserAsync(userManager, HostEmail, tenantId, "S10 host").ConfigureAwait(false);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);

        var newcomer = await CreatePlatformUserAsync(userManager, NewcomerStudentEmail, "S10 newcomer student").ConfigureAwait(false);
        var returning = await CreatePlatformUserAsync(userManager, ReturningStudentEmail, "S10 returning student").ConfigureAwait(false);

        // DEC-032/ADR-0016 — a booking names a CRM client, never a raw actor, and the badge resolves the
        // viewer the same way (BookingPage → FindByLinkedActorAsync). Both students are linked through the
        // handler the public book endpoint uses, so the page finds the same client the seed booked as.
        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var newcomerClientId = await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(newcomer.Id), NewcomerStudentEmail), cancellationToken)
            .ConfigureAwait(false);
        var returningClientId = await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(returning.Id), ReturningStudentEmail), cancellationToken)
            .ConfigureAwait(false);

        await SeedPaymentsSetupAsync(services, tenantId, host.Id, cancellationToken).ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;

        // The returning student's disqualifying class comes FIRST in the schedule but is still in the
        // FUTURE, and that is unavoidable rather than sloppy: Booking.Create refuses `nowUtc >=
        // slotStartUtc` (booking.class_already_started, #3067), so a class that has already happened cannot
        // carry a booking at all. Eligibility asks only whether a CONFIRMED booking exists in the
        // discipline — it never looks at the clock — so a future class disqualifies exactly as a past one
        // would, and the fixture states the fact the rule actually reads.
        var priorSlot = await CreatePricedSlotAsync(
            services, tenantId, "Хатха-йога — практика", now.AddDays(1), cancellationToken).ConfigureAwait(false);

        // CreateBookingHandler confirms on create when the slot has room (Booking.Confirm), so this is a
        // CONFIRMED booking in Hatha — the single fact that separates the two students.
        await services.GetRequiredService<CreateBookingHandler>()
            .HandleAsync(
                new CreateBookingCommand(
                    tenantId, new ClientId(returningClientId.Value), new SlotId(priorSlot.Id), 8,
                    TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: priorSlot.StartUtc),
                cancellationToken)
            .ConfigureAwait(false);

        // THE TRIAL SLOT. Left unbooked by design: the badge is what a student sees BEFORE booking, and
        // seeding a booking for the newcomer here would both hide the badge from them and risk a second
        // active booking on one slot (ux_bookings_active_client_slot, #3292).
        await CreatePricedSlotAsync(
            services, tenantId, "Хатха-йога — знайомство", now.AddDays(3), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Modules.Scheduling.Application.Queries.ScheduleSlotDto> CreatePricedSlotAsync(
        IServiceProvider services, TenantId tenantId, string title, DateTimeOffset startUtc, CancellationToken cancellationToken)
    {
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(
                new CreateScheduleSlotCommand(
                    tenantId,
                    title,
                    startUtc,
                    startUtc.AddHours(1),
                    8,
                    Discipline,
                    // A price is what makes a trial mean anything: TrialEligibilityLookup returns None on a
                    // free class, because a free class is already free.
                    PriceKopecks: PriceKopecks),
                cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);

        return slot;
    }

    // The three studio-level facts the trial and prepayment flows read, none of which any demo tenant had.
    private static async Task SeedPaymentsSetupAsync(
        IServiceProvider services, TenantId tenantId, Guid hostUserId, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SetTrialClassPolicyHandler>()
            .HandleAsync(
                // Free, not Discounted: this is a walk-through of the free-trial path specifically; both
                // modes are honoured now (#3643), Discounted is just not what this demo scenario seeds.
                new SetTrialClassPolicyCommand(tenantId, Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null),
                cancellationToken)
            .ConfigureAwait(false);

        // Optional rather than Required, so the walk-through covers both halves of the fork: the student is
        // offered the online-prepay choice (BookingPayFlow.Choice) and can still book pay-at-studio.
        // Required would erase the pay-at-studio branch from the demo entirely.
        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Optional), cancellationToken)
            .ConfigureAwait(false);

        // #3881 — a DECLARED placeholder (`LiqPayCredential.Placeholder`), not a plausible-looking sandbox
        // key. The previous `sandbox_demo_s10_*` strings let the checkout form generate and POST, so a
        // visitor who reached this fixture ended up on LiqPay's own `public_key_not_found` error page
        // instead of being told anything by us. `GenerateLiqPayCheckoutHandler` now refuses on the marker
        // and the app says it is a demo. The connection stays: the pay path must remain REACHABLE here, or
        // this scenario stops covering the fork it exists for.
        //
        // Both keys, packed the way the real settings UI packs them (#3392) — a bare private-key string
        // decodes as the pre-#3392 legacy shape with an empty PublicKey, which GenerateLiqPayCheckoutHandler
        // then correctly refuses as `payment.liqpay_public_key_missing`, indistinguishable in the UI from a
        // studio that never connected a provider at all (found via #3668).
        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    tenantId,
                    PaymentProvider.LiqPay,
                    LiqPayCredential.Placeholder("demo_s10").Encode(),
                    new PayoutDestination("IBAN •• 0000 · Demo S10", "ФОП Демо С10"),
                    hostUserId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private const string RetiredPublicKey = "sandbox_demo_s10_public_key";

    private static async Task TopUpPaymentCredentialAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var resolver = services.GetRequiredService<IPaymentProviderCredentialResolver>();

        string? publicKey;
        try
        {
            publicKey = (await resolver.ResolveAsync(tenantId, PaymentProvider.LiqPay, cancellationToken)
                .ConfigureAwait(false)).PublicKey;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (publicKey != RetiredPublicKey)
            return;

        var host = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByEmailAsync(HostEmail).ConfigureAwait(false);
        if (host is null)
            return;

        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    tenantId,
                    PaymentProvider.LiqPay,
                    LiqPayCredential.Placeholder("demo_s10").Encode(),
                    new PayoutDestination("IBAN •• 0000 · Demo S10", "ФОП Демо С10"),
                    host.Id),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<FlowOSUser> CreateTenantUserAsync(
        UserManager<FlowOSUser> userManager, string email, TenantId tenantId, string label)
    {
        var user = FlowOSUser.CreateTenantUser(email, tenantId);
        user.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(user, DemoPassword).ConfigureAwait(false), label);
        return user;
    }

    private static async Task<FlowOSUser> CreatePlatformUserAsync(
        UserManager<FlowOSUser> userManager, string email, string label)
    {
        var user = FlowOSUser.CreatePlatformUser(email);
        user.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(user, DemoPassword).ConfigureAwait(false), label);
        return user;
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
