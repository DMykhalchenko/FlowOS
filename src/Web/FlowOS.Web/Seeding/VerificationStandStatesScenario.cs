// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Seeding;

// #10125 — the states the #8226 board verification could not measure because no seeded account saw them (messages from other people, a payable
// booking with a provider, a waitlist place, a class moved after an alarm, a venue AND a named teacher, a student with bookings, a teacher with
// students who have visits, three people asking for the same class, rent for a studio-less teacher). ONE scenario creates each ONCE and names the
// account that sees it (references/credentials.md).
//
// Same marker as the rest of the stand — the slug `vstand` and the e-mail domain — so verification-stand-cleanup removes it. Nothing is dated in
// absolute terms: every class is placed N days after today in studio time and found again by its title in the next 30 days, so a run on a later day
// tops up what has aged out and a run on the same day changes nothing. It does nothing when the tenant is absent.
//
// Layer 1/3 (this file's first part): 5 a class with a hall AND a named teacher, 6 a payment provider the pay key can use, 3 a student with a paid,
// an unpaid and a tomorrow booking and a waitlist place.
internal sealed class VerificationStandStatesScenario : ISeedScenario
{
    public const string StudentEmail = "vstand.student@" + VerificationStandScenario.EmailDomain;
    public const string WaitlistFillerEmail = "vstand.filler@" + VerificationStandScenario.EmailDomain;
    public const string StudentName = "Олена Стенд";
    public const string InstructorName = "Ірина Верифікаційна";
    public const string HallName = "Зал «Верифікація»";

    private const string Discipline = "Hatha";
    private const long PriceKopecks = 30_000;
    private const int HallCapacity = 12;
    private const int UpcomingWindowDays = 30;

    // A shape no LiqPay account issues and no placeholder prefix: a placeholder connection is what the pay flow IGNORES (BookingPaymentFlowResolver),
    // so the pay key («Оплатити») would never show. The checkout built from these keys is refused by LiqPay itself — the key is visible, not completable.
    private const string NotAKeyPrivate = "vstand_verification_private";
    private const string NotAKeyPublic = "vstand_verification_public";

    private sealed record Spec(string Title, int DayOffset, int HourLocal, long? PriceKopecks, int Capacity, bool OwnHall);

    private static readonly Spec Venue = new("Хатха · зал і ведуча · перевірка", 2, 10, null, HallCapacity, true);
    private static readonly Spec Tomorrow = new("Хатха · завтра · перевірка", 1, 10, null, 10, false);
    private static readonly Spec Paid = new("Хатха · оплачено · перевірка", 3, 11, PriceKopecks, 10, false);
    private static readonly Spec Unpaid = new("Хатха · не оплачено · перевірка", 4, 11, PriceKopecks, 10, false);
    private static readonly Spec Waitlist = new("Хатха · черга · перевірка", 5, 12, PriceKopecks, 1, false);

    public string Name => "verification-stand-states";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(VerificationStandScenario.Slug, cancellationToken).ConfigureAwait(false);
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var host = await users.FindByEmailAsync(VerificationStandScenario.HostEmail).ConfigureAwait(false);
        if (tenant is null || host is null)
            return;

        var tenantId = new TenantId(tenant.Id.Value);
        var context = new Context(services, tenantId, services.GetRequiredService<StudioTime>(), (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow());

        await EnsureProviderAsync(services, tenantId, host.Id, cancellationToken).ConfigureAwait(false);

        var instructor = await EnsureInstructorAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var venueHall = await EnsureHallAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var defaultHall = (await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .First(h => h.Name != HallName).Id;

        var slotFor = new Dictionary<Spec, SlotRef>();
        foreach (var spec in new[] { Venue, Tomorrow, Paid, Unpaid, Waitlist })
        {
            slotFor[spec] = await EnsureSlotAsync(context, spec, spec.OwnHall ? venueHall : defaultHall, instructor, cancellationToken).ConfigureAwait(false);
        }

        await EnsureStudentBookingsAsync(context, host.Id, slotFor, cancellationToken).ConfigureAwait(false);
    }

    private sealed record Context(IServiceProvider Services, TenantId TenantId, StudioTime StudioTime, DateTimeOffset Now);

    private sealed record SlotRef(Guid Id, DateTimeOffset StartUtc, int Capacity, bool Created);

    // State 6 — the provider the pay key uses. The timing policy other than Off, a price above zero and a confirmed booking (state 3) are the rest of the chain.
    private static async Task EnsureProviderAsync(IServiceProvider services, TenantId tenantId, Guid hostUserId, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SetPaymentTimingPolicyHandler>()
            .HandleAsync(new SetPaymentTimingPolicyCommand(tenantId, PaymentTimingPolicy.Optional), cancellationToken)
            .ConfigureAwait(false);

        var owner = ConnectionOwner.Studio(tenantId);
        var existing = await services.GetRequiredService<IPaymentProviderConnectionRepository>()
            .GetByOwnerAsync(owner, cancellationToken).ConfigureAwait(false);
        if (existing.Any(c => c.Provider == PaymentProvider.LiqPay && c.Status == PaymentProviderConnectionStatus.Connected))
            return;

        await services.GetRequiredService<ConnectPaymentProviderHandler>()
            .HandleAsync(
                new ConnectPaymentProviderCommand(
                    owner, PaymentProvider.LiqPay, LiqPayCredential.Create(NotAKeyPrivate, NotAKeyPublic).Encode(),
                    new PayoutDestination("IBAN •• 0000 · Stand", "ФОП Стенд"), hostUserId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // State 5 — the named teacher: a StudioInstructor of his own, because the roster the collaborations fill is not guaranteed to hold anyone.
    private static async Task<StudioInstructorId> EnsureInstructorAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var roster = await services.GetRequiredService<IStudioInstructorRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (roster.FirstOrDefault(i => i.DisplayName == InstructorName) is { } known)
            return known.Id;

        var created = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, InstructorName), cancellationToken).ConfigureAwait(false);
        return new StudioInstructorId(created.Id);
    }

    private static async Task<HallId> EnsureHallAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (halls.FirstOrDefault(h => h.Name == HallName) is { } known)
            return known.Id;

        return await services.GetRequiredService<CreateHallHandler>()
            .HandleAsync(new CreateHallCommand(tenantId, HallName, HallCapacity, Equipment: null, PhotoUrl: null), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<SlotRef> EnsureSlotAsync(
        Context context, Spec spec, HallId hallId, StudioInstructorId instructor, CancellationToken cancellationToken)
    {
        var slots = context.Services.GetRequiredService<IScheduleSlotRepository>();
        var upcoming = await slots.GetInWindowAsync(context.TenantId, context.Now, context.Now.AddDays(UpcomingWindowDays), cancellationToken).ConfigureAwait(false);
        if (upcoming.FirstOrDefault(s => s.Title == spec.Title) is { TimeRange: { } range } existing)
            return new SlotRef(existing.Id.Value, range.StartUtc, spec.Capacity, Created: false);

        var startUtc = context.StudioTime.StartOfDay(context.StudioTime.Today.AddDays(spec.DayOffset)).AddHours(spec.HourLocal);
        var slot = await context.Services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(
                new CreateScheduleSlotCommand(
                    context.TenantId, spec.Title, startUtc, startUtc.AddHours(1), spec.Capacity, Discipline,
                    HallId: hallId, InstructorId: instructor, PriceKopecks: spec.PriceKopecks),
                cancellationToken)
            .ConfigureAwait(false);

        await context.Services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(context.TenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);
        return new SlotRef(slot.Id, slot.StartUtc, spec.Capacity, Created: true);
    }

    // State 3 — one student, one slot per state (ux_bookings_active_client_slot allows one active booking per client and slot). The unpaid booking is left
    // alone; the paid one gets a recorded cash payment (no provider needed); the waitlist place needs a full class, so a second client takes its only seat.
    private static async Task EnsureStudentBookingsAsync(
        Context context, Guid hostUserId, Dictionary<Spec, SlotRef> slotFor, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var student = await users.FindByEmailAsync(StudentEmail).ConfigureAwait(false);
        var studentActor = student is null
            ? await DemoPeople.CreateStudentAsync(services, StudentEmail, StudentName, avatarFile: null, cancellationToken).ConfigureAwait(false)
            : new PlatformActorId(student.Id);

        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var studentClient = new BookingClientId((await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(context.TenantId, studentActor, StudentEmail), cancellationToken).ConfigureAwait(false)).Value);

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        var bookedNow = new Dictionary<Spec, Guid>();
        foreach (var spec in new[] { Tomorrow, Paid, Unpaid })
        {
            if (await BookAsync(context, slotFor[spec], studentClient, cancellationToken).ConfigureAwait(false) is { } bookingId)
                bookedNow[spec] = bookingId;
        }

        var waitSlot = slotFor[Waitlist];
        var filler = await EnsureFillerClientAsync(context, cancellationToken).ConfigureAwait(false);
        var fillerBooked = await BookAsync(context, waitSlot, filler, cancellationToken).ConfigureAwait(false) is not null;
        if (fillerBooked || waitSlot.Created)
        {
            await services.GetRequiredService<JoinWaitlistHandler>()
                .HandleAsync(
                    new JoinWaitlistCommand(
                        context.TenantId, studentClient, new BookingSlotId(waitSlot.Id), waitSlot.Capacity, waitSlot.StartUtc,
                        SlotStatusIsBookingOpen: true, BookerIsSlotInstructor: false),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        // The order of a booking is made by the outbox (BookingConfirmed → Payments), so it has to exist before a payment is recorded against it.
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        if (bookedNow.TryGetValue(Paid, out var paidBookingId))
        {
            await services.GetRequiredService<RecordOfflinePaymentHandler>()
                .HandleAsync(
                    new RecordOfflinePaymentCommand(
                        context.TenantId, ConnectionOwner.Studio(context.TenantId), PaymentClientId.ForCrmClient(studentClient.Value),
                        BookingPaymentOrderId.For(paidBookingId), PriceKopecks, "Оплата заняття — перевірка", "Cash", StudentName),
                    cancellationToken)
                .ConfigureAwait(false);
            await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
        }
    }

    // A booking is created only when the client has no live one on the slot, so a second run changes nothing. Returns the booking id when it made one.
    private static async Task<Guid?> BookAsync(Context context, SlotRef slot, BookingClientId client, CancellationToken cancellationToken)
    {
        var bookings = context.Services.GetRequiredService<IBookingRepository>();
        var onSlot = await bookings.GetBySlotIdsAsync([new BookingSlotId(slot.Id)], cancellationToken).ConfigureAwait(false);
        if (onSlot.Any(b => b.ClientId == client && b.Status != BookingStatus.Cancelled))
            return null;

        var booking = await context.Services.GetRequiredService<CreateBookingHandler>()
            .HandleAsync(
                new CreateBookingCommand(
                    context.TenantId, client, new BookingSlotId(slot.Id), slot.Capacity, TenantSuspended: false,
                    BookerIsSlotInstructor: false, SlotStartUtc: slot.StartUtc, SlotStatusIsBookingOpen: true),
                cancellationToken)
            .ConfigureAwait(false);
        return booking.Id;
    }

    private static async Task<BookingClientId> EnsureFillerClientAsync(Context context, CancellationToken cancellationToken)
    {
        var clients = context.Services.GetRequiredService<IClientRepository>();
        var known = await clients.FindByEmailAsync(context.TenantId, WaitlistFillerEmail, cancellationToken).ConfigureAwait(false);
        if (known is not null)
            return new BookingClientId(known.Id.Value);

        var created = await context.Services.GetRequiredService<CreateClientHandler>()
            .HandleAsync(new CreateClientCommand(context.TenantId, "Заповнювач", "Стенд", WaitlistFillerEmail, Phone: null, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
        return new BookingClientId(created.Id);
    }
}
