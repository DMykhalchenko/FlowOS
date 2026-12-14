// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 4 (D4a) — the stand state «student-debt». What a student can owe, as the product has it today (D25-W1: the word «борг» waits for a debt mechanic; what exists is an unpaid booking with
// a «Оплатіть до» moment, #7323/#8150): a studio that requires payment before the class (PaymentTimingPolicy.Required, a provider connected), a priced class a few days ahead, and a student with an
// account who has booked it and not paid. The order is not made here: it is what OrderOnBookingConfirmedHandler makes from the confirmed booking when the outbox is drained, the same way a real
// booking makes it, so the state holds the obligation the product would hold and not one a seed invented.
//
// Idempotent: skips when its studio exists, like every demo scenario.
internal sealed class DemoStudentDebtScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-debt";
    public const string HostEmail = "debt.host@demo.flowos.ua";
    public const string StudentEmail = "debt.student@demo.flowos.ua";
    public const string DemoPassword = "Demo!Debt#2026";

    internal const string ClassTitle = "Заняття, яке чекає оплати";
    internal const long PriceKopecks = 25_000;
    internal const int ClassInDays = 3;

    public string Name => "demo-student-debt";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Оплата перед заняттям", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "debt host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // Payment before the class, with a provider connected: the two facts that give a booking an obligation and a deadline. The credential is the declared placeholder, so no checkout can reach a real provider.
        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Required), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    ConnectionOwner.Studio(tenantId),
                    PaymentProvider.LiqPay,
                    LiqPayCredential.Placeholder("demo_debt").Encode(),
                    new PayoutDestination("IBAN •• 0000 · Demo Debt", "ФОП Демо Борг"),
                    host.Id),
                cancellationToken)
            .ConfigureAwait(false);

        var now = SeedClock.Now(services);
        var slotStart = now.AddDays(ClassInDays);
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(tenantId, ClassTitle, slotStart, slotStart.AddHours(1), 8, "Hatha", PriceKopecks: PriceKopecks), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);

        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "debt student");
        var clientId = await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), StudentEmail), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<CreateBookingHandler>().HandleAsync(
            new CreateBookingCommand(
                tenantId, new ClientId(clientId.Value), new SlotId(slot.Id), 8,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: slotStart,
                SlotStatusIsBookingOpen: true, MembershipId: null)
            { Author = BookingAuthor.Person },
            cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
