// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Web.Account;
using FlowOS.Web.Payments;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ShopOrderDto = FlowOS.Modules.Shop.Application.Queries.OrderDto;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 5 (D4a, D9) — the stand state «student-payments»: the student who has PAID, been REFUNDED and OWES, the person whose «Мої оплати» page the help article walks (#11061). The payments page of a
// student lists what they paid, so the help capture needs a student that has some: three things are held against ONE linked client of a studio that takes payment before the class — a shop order paid in cash,
// a shop order paid in cash and given back (a refund through RefundPaymentHandler), and a booked class nobody has paid (the debt, as «student-debt» has it). Every row is the product's own: orders come from
// PlaceOrderHandler and from the confirmed booking (OrderOnBookingConfirmedHandler, once the outbox is drained), payments from RecordOfflinePaymentHandler, the refund from RefundPaymentHandler.
//
// Idempotent: skips when its studio exists, like every demo scenario.
internal sealed class DemoStudentPaymentsScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-pays";
    public const string HostEmail = "pays.host@demo.flowos.ua";
    public const string StudentEmail = "pays.student@demo.flowos.ua";
    public const string DemoPassword = "Demo!Pays#2026";
    internal const string StudentDisplayName = "Софія Бондар";

    internal const string ClassTitle = "Заняття, яке чекає оплати";
    internal const long ClassPriceKopecks = 25_000;
    internal const long ProductPriceKopecks = 30_000;
    internal const int ClassInDays = 3;
    internal const string GiftPlanName = "8 занять";
    internal const long GiftPlanPriceKopecks = 160_000;

    public string Name => "demo-student-payments";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo — Мої оплати", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        // A reset runs only this state's scenario, so the synthetic number is confirmed here: an account without a confirmed phone is held on «Безпека».
        host.PhoneNumberConfirmed = SeedPhones.IsSynthetic(host.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "payments host");
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        // Payment before the class, with a provider connected: what gives the booked class an obligation and a deadline. The credential is the declared placeholder, so no checkout reaches a real provider — unless the stand
        // carries a LiqPay SANDBOX pair (VerificationStandOptions, #11172): then the rail can charge, the booking link offers the card row, and the help capture can walk the pay steps; a sandbox pair moves no real money.
        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Required), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    ConnectionOwner.Studio(tenantId),
                    PaymentProvider.LiqPay,
                    RailCredential(services).Encode(),
                    new PayoutDestination("IBAN •• 0000 · Demo Pays", "ФОП Демо Оплати"),
                    host.Id),
                cancellationToken)
            .ConfigureAwait(false);

        // The membership kind the help article «Як подарувати абонемент» walks: sold as a gift, so with the release flag on its purchase page offers «У подарунок».
        await services.GetRequiredService<CreateMembershipPlanHandler>()
            .HandleAsync(new CreateMembershipPlanCommand(tenantId, GiftPlanName, VisitCount: 8, IsUnlimited: false, ValidityDays: 60, PriceKopecks: GiftPlanPriceKopecks, GiftValidMonths: 6), cancellationToken)
            .ConfigureAwait(false);

        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        student.PhoneNumberConfirmed = SeedPhones.IsSynthetic(student.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "payments student");
        // The student profile is what «Безпека» draws the contact switches for: the help article «Хто бачить ваш телефон і пошту» walks this person (#11636).
        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(new PlatformActorId(student.Id), StudentDisplayName), cancellationToken)
            .ConfigureAwait(false);
        var clientId = await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, new PlatformActorId(student.Id), StudentEmail), cancellationToken)
            .ConfigureAwait(false);

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        // Two shop orders for the student: the Payments order of each is provisioned from the event, so it is delivered before anything settles it.
        var product = await services.GetRequiredService<CreateProductHandler>()
            .HandleAsync(new CreateProductCommand(tenantId, "Абонементна картка", "Інвентар", ProductPriceKopecks, 20), cancellationToken)
            .ConfigureAwait(false);
        var place = services.GetRequiredService<PlaceOrderHandler>();
        async Task<ShopOrderDto> PlaceAsync() =>
            await place.HandleAsync(new PlaceOrderCommand(
                    tenantId, new FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId(clientId.Value), [new OrderItemRequest(product.Id, 1)]), cancellationToken)
                .ConfigureAwait(false);
        var paid = await PlaceAsync().ConfigureAwait(false);
        var refunded = await PlaceAsync().ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        var record = services.GetRequiredService<RecordOfflinePaymentHandler>();
        async Task<PaymentId> CashAsync(ShopOrderDto order) =>
            await record.HandleAsync(new RecordOfflinePaymentCommand(
                    tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(order.ClientId), ShopOrderPaymentOrderId.For(order.Id),
                    order.TotalKopecks, "Оплата замовлення", "cash"), cancellationToken).ConfigureAwait(false);

        // Paid: what the student sees as «оплачено».
        await CashAsync(paid).ConfigureAwait(false);

        // Paid and given back: «повернено».
        var refundedPayment = await CashAsync(refunded).ConfigureAwait(false);
        // The order is confirmed by its settlement before the money goes back: an order refunded while still waiting would be asking for it again (#9392).
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<RefundPaymentHandler>()
            .HandleAsync(new RefundPaymentCommand(
                tenantId, ConnectionOwner.Studio(tenantId), refundedPayment, "Повернення: не підійшло", "seed", "pays-refund-1"), cancellationToken)
            .ConfigureAwait(false);

        // Owed: a booked class nobody has paid, with a «pay by» moment.
        var now = SeedClock.Now(services);
        var slotStart = now.AddDays(ClassInDays);
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(tenantId, ClassTitle, slotStart, slotStart.AddHours(1), 8, "Hatha", PriceKopecks: ClassPriceKopecks), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);
        var booking = await services.GetRequiredService<CreateBookingHandler>().HandleAsync(
            new CreateBookingCommand(
                tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(clientId.Value), new SlotId(slot.Id), 8,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: slotStart,
                SlotStatusIsBookingOpen: true, MembershipId: null)
            { Author = BookingAuthor.Person },
            cancellationToken).ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        await IssueStandLinkAsync(services, tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(booking.Id), cancellationToken).ConfigureAwait(false);
    }

    // The sandbox pair of the stand when BOTH halves are configured, else the placeholder. The values are never logged or returned from here beyond the credential that is encrypted by the connect command.
    private static LiqPayCredential RailCredential(IServiceProvider services)
    {
        var stand = services.GetService<IOptions<VerificationStandOptions>>()?.Value;
        return stand is { LiqPaySandboxPublicKey.Length: > 0, LiqPaySandboxPrivateKey.Length: > 0 }
            ? LiqPayCredential.Create(stand.LiqPaySandboxPrivateKey, stand.LiqPaySandboxPublicKey)
            : LiqPayCredential.Placeholder("demo_pays");
    }

    // The booking's personal link (`/b/{token}`), for the help article «Як оплатити за посиланням»: a token derived from the stand secret, so the capture run can compute it (StandBookingLink). Only on a stand that has a
    // secret; without one the booking keeps no link, and the article's step reports that as a finding instead of walking a link nobody could open.
    private static async Task IssueStandLinkAsync(IServiceProvider services, TenantId tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId bookingId, CancellationToken cancellationToken)
    {
        var secret = services.GetService<IOptions<VerificationStandOptions>>()?.Value.Secret;
        if (string.IsNullOrEmpty(secret) || secret.Length < VerificationStandSession.MinSecretLength)
            return;

        var repository = services.GetRequiredService<IBookingRepository>();
        var booking = await repository.FindAsync(bookingId, tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");
        var hash = BookingPersonalLink.Hash(StandBookingLink.Token(secret, TenantSlug));

        // The hash is unique and the token is the same for every generation, and a reset ARCHIVES the old generation without deleting its booking, which still holds the hash. The old booking gives its link up first
        // (so its old address stops working, which is right for an archived generation) and is saved on its own, so the unique index is never violated between the two writes. It is revoked, not re-issued: an old
        // booking that was CANCELLED (an unpaid one is, with time) cannot take a new link, and when this step quietly kept going the token went on opening that cancelled booking and the new generation had none (#11172).
        if (await repository.FindByPersonalLinkHashAsync(hash, cancellationToken).ConfigureAwait(false) is { } previous && previous.Id != booking.Id)
        {
            previous.RevokePersonalLink();
            await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        booking.IssuePersonalLink(hash);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
