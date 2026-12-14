// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using ActOccurrenceId = FlowOS.Modules.Attendance.Domain.ValueObjects.ActOccurrenceId;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using ActSubject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;
using ActCommitKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Seeding;

// #10125 — the states the #8226 board verification could not measure because no seeded account saw them (messages from other people, a payable
// booking with a provider, a waitlist place, a class moved after an alarm, a venue AND a named teacher, a student with bookings, a teacher with
// students who have visits, three people asking for the same class, rent for a studio-less teacher). ONE scenario creates each ONCE and names the
// account that sees it (references/credentials.md).
//
// Same marker as the rest of the stand — the slug `vstand` and the e-mail domain — so a reset of the state stand-verification archives it. Nothing is dated in
// absolute terms: every class is placed N days after today in studio time and found again by its title in the next 30 days, so a run on a later day
// tops up what has aged out and a run on the same day changes nothing. It does nothing when the tenant is absent.
//
// Layer 1/3: 5 a class with a hall AND a named teacher, 6 a payment provider the pay key can use, 3 a student with a paid, an unpaid and a tomorrow booking
// and a waitlist place. Layer 2/3: 1 messages from another person, 2 feed events (a payment and a class to mark), 4 a class moved after an alarm.
// Layer 3/3: 7 a teacher with students who have visits, 8 three people asking for the same class, 9 rent for a studio-less teacher.
// Then (#10176): the stand has a street address and the named teacher of the hall class is linked to an account, so «Де · Маршрут» and «Написати» show.
// Then (#9865): 10 photos — an avatar and a gallery for the teacher, a logo and a gallery for the space — so the filled forms of the photo pattern (D52-P7) can be measured without a write to staging.
internal sealed class VerificationStandStatesScenario : ISeedScenario
{
    public const string StudentEmail = "vstand.student@" + VerificationStandScenario.EmailDomain;
    public const string WaitlistFillerEmail = "vstand.filler@" + VerificationStandScenario.EmailDomain;
    public const string StudentName = "Олена Стенд";
    public const string InstructorName = "Ірина Верифікаційна";
    public const string HallName = "Зал «Верифікація»";
    public const string RenterEmail = "vstand.renter@" + VerificationStandScenario.EmailDomain;

    private const string Discipline = "Hatha";
    private const long PriceKopecks = 30_000;
    private const int HallCapacity = 12;
    private const int UpcomingWindowDays = 30;

    // A shape no LiqPay account issues and no placeholder prefix: a placeholder connection is what the pay flow IGNORES (BookingPaymentFlowResolver),
    // so the pay key («Оплатити») would never show. The checkout built from these keys is refused by LiqPay itself — the key is visible, not completable.
    private const string NotAKeyPrivate = "vstand_verification_private";
    private const string NotAKeyPublic = "vstand_verification_public";

    private sealed record Spec(string Title, int DayOffset, int HourLocal, long? PriceKopecks, int Capacity, bool OwnHall);

    // One hour for each of the six, never shared: a slot is found again by title only while it is upcoming, so once it has started the next boot creates it anew a few days further on,
    // and two specs that share an hour (with the same instructor, or the same hall) meet on the same date sooner or later and the guard refuses the second (#11067: Tomorrow at 10:00
    // landed on Venue at 10:00 and cut the rest of the scenario on every boot after it). The rest of the stand keeps 09:00 (the rented class) and 18:00 (the classes).
    private static readonly Spec Venue = new("Хатха · зал і ведуча · перевірка", 2, 10, null, HallCapacity, true);
    private static readonly Spec Tomorrow = new("Хатха · завтра · перевірка", 1, 8, null, 10, false);
    private static readonly Spec Paid = new("Хатха · оплачено · перевірка", 3, 11, PriceKopecks, 10, false);
    private static readonly Spec Unpaid = new("Хатха · не оплачено · перевірка", 4, 16, PriceKopecks, 10, false);
    private static readonly Spec Waitlist = new("Хатха · черга · перевірка", 5, 12, PriceKopecks, 1, false);
    private static readonly Spec Moved = new("Хатха · перенесено · перевірка", 6, 14, null, 10, false);

    internal static IReadOnlyList<int> SlotHoursLocal => [Venue.HourLocal, Tomorrow.HourLocal, Paid.HourLocal, Unpaid.HourLocal, Waitlist.HourLocal, Moved.HourLocal];

    private const string MarkTitle = "Хатха · відмітьте · перевірка";
    private const string VisitedEarlierTitle = "Хатха · відвідано · перевірка";
    private const string VisitedLatelyTitle = "Хатха · відвідано вчора · перевірка";
    private const string RentedClassTitle = "Йога в оренді · перевірка";
    private const long RentPerClassKopecks = 30_000;

    // Three students who stand for «three people»: they attended the teacher's classes (state 7), asked for the same class and declared the same discipline (state 8),
    // and are the space's clients, which is what the discipline interest is counted over.
    private static readonly (string Email, string Name)[] Crowd =
    [
        ("vstand.crowd1@" + VerificationStandScenario.EmailDomain, "Марія Стенд"),
        ("vstand.crowd2@" + VerificationStandScenario.EmailDomain, "Дарина Стенд"),
        ("vstand.crowd3@" + VerificationStandScenario.EmailDomain, "Софія Стенд"),
    ];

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
        var context = new Context(services, tenantId, services.GetRequiredService<StudioTime>(), SeedClock.Now(services));

        await EnsureProviderAsync(services, tenantId, host.Id, cancellationToken).ConfigureAwait(false);

        await EnsureStreetAddressAsync(services, tenant, cancellationToken).ConfigureAwait(false);

        var instructor = await EnsureInstructorAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await EnsureInstructorAccountAsync(services, tenantId, instructor, cancellationToken).ConfigureAwait(false);
        var venueHall = await EnsureHallAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        var defaultHall = (await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false))
            .First(h => h.Name != HallName).Id;

        var slotFor = new Dictionary<Spec, SlotRef>();
        foreach (var spec in new[] { Venue, Tomorrow, Paid, Unpaid, Waitlist, Moved })
        {
            slotFor[spec] = await EnsureSlotAsync(context, spec, spec.OwnHall ? venueHall : defaultHall, instructor, cancellationToken).ConfigureAwait(false);
        }

        var (studentActor, studentClient) = await EnsureStudentBookingsAsync(context, host.Id, slotFor, cancellationToken).ConfigureAwait(false);

        await EnsureMessagesAsync(context, studentActor, cancellationToken).ConfigureAwait(false);
        await EnsureFeedEventsAsync(context, new PlatformActorId(host.Id), defaultHall, instructor, cancellationToken).ConfigureAwait(false);
        await EnsureMovedClassAsync(context, slotFor[Moved], studentClient, cancellationToken).ConfigureAwait(false);

        var teacher = await users.FindByEmailAsync(VerificationStandScenario.ActiveTeacherEmail).ConfigureAwait(false);
        if (teacher is null)
            return;

        var crowd = await EnsureCrowdAsync(context, cancellationToken).ConfigureAwait(false);
        await EnsureVisitsAsync(context, new PlatformActorId(host.Id), new PlatformActorId(teacher.Id), defaultHall, instructor, crowd, cancellationToken).ConfigureAwait(false);
        await EnsureDemandAsync(context, new PlatformActorId(host.Id), new PlatformActorId(teacher.Id), crowd, cancellationToken).ConfigureAwait(false);
        await EnsureRentAsync(context, cancellationToken).ConfigureAwait(false);
        await EnsurePhotosAsync(context, teacher, cancellationToken).ConfigureAwait(false);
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
    internal static async Task<StudioInstructorId> EnsureInstructorAsync(IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var roster = await services.GetRequiredService<IStudioInstructorRepository>().GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (roster.FirstOrDefault(i => i.DisplayName == InstructorName) is { } known)
            return known.Id;

        var created = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, InstructorName), cancellationToken).ConfigureAwait(false);
        return new StudioInstructorId(created.Id);
    }

    // #10176 — the «Де · Маршрут» row of a tenant-scoped class reads the space's street address, so the stand needs one. Only while it has none (an address typed by hand is
    // theirs); the rest of the settings record is carried over because UpdateStudioSettings replaces it whole.
    private static async Task EnsureStreetAddressAsync(IServiceProvider services, Tenant tenant, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(tenant.StreetAddress))
            return;

        var place = DemoPeople.Kyiv;
        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(new UpdateStudioSettingsCommand(
                new TenantId(tenant.Id.Value), Actor: "seed", StreetAddress: place.Street,
                AddressLocality: string.IsNullOrWhiteSpace(tenant.AddressLocality) ? place.City : tenant.AddressLocality,
                Telephone: tenant.Telephone, GoogleBusinessProfileUrl: tenant.GoogleBusinessProfileUrl, TimeZoneId: tenant.TimeZoneId,
                Coordinates: tenant.Coordinates ?? GeoCoordinates.Create(place.Latitude, place.Longitude)), cancellationToken)
            .ConfigureAwait(false);
    }

    // #10176 — «Веде · Написати» needs a teacher with an account. The named teacher is linked to the stand's active teacher `vstand.active`, who already has the
    // edge to the stand student (state 1) that a message needs. Only while the instructor is unlinked.
    internal static async Task EnsureInstructorAccountAsync(
        IServiceProvider services, TenantId tenantId, StudioInstructorId instructor, CancellationToken cancellationToken)
    {
        var teacher = await services.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByEmailAsync(VerificationStandScenario.ActiveTeacherEmail).ConfigureAwait(false);
        if (teacher is null)
            return;

        var known = await services.GetRequiredService<IStudioInstructorRepository>().FindAsync(instructor, tenantId, cancellationToken).ConfigureAwait(false);
        if (known is null || known.LinkedActorId.HasValue)
            return;

        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, instructor, new PlatformActorId(teacher.Id)), cancellationToken)
            .ConfigureAwait(false);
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
    private static async Task<(PlatformActorId Actor, BookingClientId Client)> EnsureStudentBookingsAsync(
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

        return (studentActor, studentClient);
    }

    // State 1 — a person writes to the student. A person-to-person conversation needs a TeacherStudentEdge (WriteBasisPolicy), and a message is unread for the
    // student while it is after her ReadUpTo and not hers, so nothing marks the conversation read. The outbox is left to the host's own drain: a push row for
    // the recipient is what a real message makes.
    private static async Task EnsureMessagesAsync(Context context, PlatformActorId student, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var teacher = await services.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByEmailAsync(VerificationStandScenario.ActiveTeacherEmail).ConfigureAwait(false);
        if (teacher is null)
            return;

        var teacherActor = new PlatformActorId(teacher.Id);
        var from = ConversationParty.Person(teacherActor);
        var to = ConversationParty.Person(student);
        if (await services.GetRequiredService<IConversationRepository>().FindByPairAsync(from, to, cancellationToken).ConfigureAwait(false) is not null)
            return;

        await services.GetRequiredService<EstablishTeacherEdgeHandler>()
            .HandleAsync(new EstablishTeacherEdgeCommand(teacherActor, student), cancellationToken).ConfigureAwait(false);

        var send = services.GetRequiredService<SendMessageHandler>();
        foreach (var text in new[]
        {
            "Вітаю, Олено! Дякую, що записалися на хатху.",
            "Візьміть, будь ласка, килимок і воду — решту знайдете в залі.",
            "Якщо не встигаєте, напишіть мені до ранку, перенесемо.",
        })
        {
            await send.HandleAsync(new SendMessageCommand(teacherActor, from, to, text), cancellationToken).ConfigureAwait(false);
        }
    }

    // State 2 — the rows of «Події» that are typed. «Надійшла оплата за ваше заняття» (payment.host_received) needs no step of its own: the cash payment recorded for the
    // paid booking (state 3) is a settlement, and PaymentHostNotificationHandler addresses the studio's host with it. «Відмітьте» is an open action item of a class that has
    // ended and was not marked: an occurrence opened and NOT sealed, which reaches the space's staff through the outbox.
    private static async Task EnsureFeedEventsAsync(
        Context context, PlatformActorId host, HallId hallId, StudioInstructorId instructor, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var recent = await slots.GetInWindowAsync(context.TenantId, context.Now.AddDays(-2), context.Now, cancellationToken).ConfigureAwait(false);
        if (recent.Any(s => s.Title == MarkTitle))
            return;

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        var ended = await CreateEndedClassAsync(services, context.TenantId, MarkTitle, context.Now.AddHours(-2), hallId, instructor, cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenActOccurrenceHandler>()
            .HandleAsync(
                new OpenActOccurrenceCommand(context.TenantId, new ActSlotId(ended.Id), ActSubject.From(host), ended.EndUtc, Discipline),
                cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    // #12792 — the historical create asks no availability guard and these times follow the clock, so the hour may hold a class of an earlier boot: step back to a free one, or the database
    // refuses the row and the rest of the scenario is skipped.
    internal static async Task<ScheduleSlotDto> CreateEndedClassAsync(
        IServiceProvider services, TenantId tenantId, string title, DateTimeOffset latestStartUtc, HallId hallId, StudioInstructorId instructor,
        CancellationToken cancellationToken)
    {
        var slots = services.GetRequiredService<IScheduleSlotRepository>();
        var length = TimeSpan.FromHours(1);
        var startUtc = latestStartUtc;
        while (await slots.GetOverlappingAsync(tenantId, startUtc, startUtc + length, hallId, instructor, excludeSlotId: null, cancellationToken)
                   .ConfigureAwait(false) is { Count: > 0 } taken)
        {
            startUtc = taken.Min(s => s.TimeRange!.Value.StartUtc) - length;
        }

        return await services.GetRequiredService<CreateHistoricalScheduleSlotHandler>()
            .HandleAsync(
                new CreateHistoricalScheduleSlotCommand(
                    tenantId, title, startUtc, startUtc + length, 10, Discipline, HallId: hallId, InstructorId: instructor),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // State 4 — a class moved after an alarm and waiting for a new time (ActualMovedPending). The class is booked first (a booking on a started class is
    // refused), then the alarm is entered and the class moved; the host's action item and the booked student's notice come through the outbox. It is NOT
    // resolved: ChooseNewTime is the host's act on the screen being measured.
    private static async Task EnsureMovedClassAsync(Context context, SlotRef slot, BookingClientId student, CancellationToken cancellationToken)
    {
        if (!slot.Created)
            return;

        var services = context.Services;
        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        await BookAsync(context, slot, student, cancellationToken).ConfigureAwait(false);

        var slotId = new ScheduleSlotId(slot.Id);
        await services.GetRequiredService<EnterSlotAlarmHandler>()
            .HandleAsync(new EnterSlotAlarmCommand(context.TenantId, slotId), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<MoveAlarmedSlotHandler>()
            .HandleAsync(new MoveAlarmedSlotCommand(context.TenantId, slotId), cancellationToken).ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<PlatformActorId>> EnsureCrowdAsync(Context context, CancellationToken cancellationToken)
    {
        var users = context.Services.GetRequiredService<UserManager<FlowOSUser>>();
        var resolveClient = context.Services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var actors = new List<PlatformActorId>();
        foreach (var (email, name) in Crowd)
        {
            var user = await users.FindByEmailAsync(email).ConfigureAwait(false);
            var actor = user is null
                ? await DemoPeople.CreateStudentAsync(context.Services, email, name, avatarFile: null, cancellationToken).ConfigureAwait(false)
                : new PlatformActorId(user.Id);
            // A linked client with a name: the teacher's list reads the first name from it, and the discipline interest counts only the space's linked, active clients.
            await resolveClient.HandleAsync(new ResolveOrCreateLinkedClientCommand(context.TenantId, actor, email, name), cancellationToken).ConfigureAwait(false);
            actors.Add(actor);
        }

        return actors;
    }

    // State 7 — students who have visits. A visit is a TeacherClientAct, written only by the outbox handler of a SEALED occurrence with the teacher and a student present, so
    // two classes that already happened are conducted the real way (open → present → seal): the first with all three, the second with two (visits 2, 2, 1; last visit
    // «вчора» or earlier). The studio's host conducts and the teacher is the expected teacher. No plan «3 з 8»: it needs the teacher's own learning plan, which is not a visit.
    private static async Task EnsureVisitsAsync(
        Context context, PlatformActorId host, PlatformActorId teacher, HallId hallId, StudioInstructorId instructor, IReadOnlyList<PlatformActorId> crowd,
        CancellationToken cancellationToken)
    {
        var services = context.Services;
        var recent = await services.GetRequiredService<IScheduleSlotRepository>()
            .GetInWindowAsync(context.TenantId, context.Now.AddDays(-10), context.Now, cancellationToken).ConfigureAwait(false);
        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        foreach (var (title, dayOffset, present) in new[] { (VisitedEarlierTitle, -3, crowd), (VisitedLatelyTitle, -1, (IReadOnlyList<PlatformActorId>)crowd.Take(2).ToList()) })
        {
            if (recent.Any(s => s.Title == title))
                continue;

            var startUtc = context.StudioTime.StartOfDay(context.StudioTime.Today.AddDays(dayOffset)).AddHours(9);
            var slot = await CreateEndedClassAsync(services, context.TenantId, title, startUtc, hallId, instructor, cancellationToken)
                .ConfigureAwait(false);

            var hostSubject = ActSubject.From(host);
            var teacherSubject = ActSubject.From(teacher);
            var studentSubjects = present.Select(ActSubject.From).ToList();
            var occurrence = await services.GetRequiredService<OpenActOccurrenceHandler>()
                .HandleAsync(
                    new OpenActOccurrenceCommand(context.TenantId, new ActSlotId(slot.Id), hostSubject, slot.EndUtc, Discipline, teacherSubject, studentSubjects),
                    cancellationToken)
                .ConfigureAwait(false);
            var occurrenceId = new ActOccurrenceId(occurrence.OccurrenceId);

            await services.GetRequiredService<RecordTeacherPresentHandler>()
                .HandleAsync(new RecordTeacherPresentCommand(context.TenantId, occurrenceId, teacherSubject, hostSubject), cancellationToken).ConfigureAwait(false);
            var recordStudent = services.GetRequiredService<RecordStudentPresentHandler>();
            foreach (var student in studentSubjects)
            {
                await recordStudent
                    .HandleAsync(new RecordStudentPresentCommand(context.TenantId, occurrenceId, student, hostSubject, ActCommitKind.Booked), cancellationToken)
                    .ConfigureAwait(false);
            }

            await services.GetRequiredService<SealActOccurrenceHandler>()
                .HandleAsync(new SealActOccurrenceCommand(context.TenantId, occurrenceId, hostSubject), cancellationToken).ConfigureAwait(false);
        }

        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    // State 8 — a group needs three DIFFERENT people (AggregateDisclosure.MinimumGroupSize). Both kinds are asked for: three open requests for the same hour of the same
    // weekday in the same format, and three of the space's linked clients who declared the same discipline. A request expires when its window passes, so the guard is the
    // demand itself, read the way the page reads it: a second boot on the same day changes nothing, a boot after the window has passed asks again.
    private static async Task EnsureDemandAsync(
        Context context, PlatformActorId host, PlatformActorId teacher, IReadOnlyList<PlatformActorId> crowd, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var demand = await services.GetRequiredService<GetSpaceDemandHandler>()
            .HandleAsync(new GetSpaceDemandQuery(host, context.TenantId, context.StudioTime.Id), cancellationToken).ConfigureAwait(false);

        if (demand.SessionRequests.Count == 0)
        {
            var window = context.StudioTime.StartOfDay(context.StudioTime.Today.AddDays(5)).AddHours(15);
            var request = services.GetRequiredService<RequestSessionInterestHandler>();
            foreach (var student in crowd)
            {
                await request
                    .HandleAsync(new RequestSessionInterestCommand(student, teacher, window, SeekWhen.At(window, context.StudioTime.Zone), SessionFormat.Group, Note: null, StudioHint: context.TenantId), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        if (demand.DisciplineInterest.Count == 0)
        {
            var preferences = services.GetRequiredService<SetStudentDisciplinePreferencesHandler>();
            foreach (var student in crowd)
                await preferences.HandleAsync(new SetStudentDisciplinePreferencesCommand(student, ["Yin"]), cancellationToken).ConfigureAwait(false);
        }
    }

    // State 9 — rent for a studio-less teacher. A teacher with no studio of their own rents the stand's hall by the class; the classes they create under the lease raise a rent
    // charge each (RentChargeOnScheduleCreatedHandler, through the outbox, which is why the grant is delivered BEFORE the classes are made). The three charges stand in three
    // states: paid, waived, owed. A renter of their own, not `vstand.solo`: the extras scenario tops up the solo teacher's venue-less class only while that teacher has no class in
    // the next 30 days, and rented classes would make it skip. Created once: the lease runs 120 days from the seed.
    private static async Task EnsureRentAsync(Context context, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var users = services.GetRequiredService<UserManager<FlowOSUser>>();
        var renter = await users.FindByEmailAsync(RenterEmail).ConfigureAwait(false);
        var renterActor = renter is null
            ? (await DemoPeople.CreatePractitionerAsync(
                services, RenterEmail, "Орися Орендарка", ["Yin"], hostTenantId: null, avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false)).ActorId
            : new PlatformActorId(renter.Id);

        var leases = services.GetRequiredService<IHostLeaseRepository>();
        if ((await leases.ListForGranteeAsync(renterActor, cancellationToken).ConfigureAwait(false)).Any(l => l.TenantId == context.TenantId))
            return;

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);
        var todayUtc = new DateTimeOffset(context.Now.UtcDateTime.Date, TimeSpan.Zero);
        var lease = await services.GetRequiredService<ProposeHostLeaseHandler>()
            .HandleAsync(new ProposeHostLeaseCommand(context.TenantId, renterActor, HallId: null, todayUtc, context.Now.AddDays(120), RentPerClassKopecks), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AcceptHostLeaseHandler>()
            .HandleAsync(new AcceptHostLeaseCommand(context.TenantId, lease.Id, renterActor), cancellationToken).ConfigureAwait(false);
        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        var create = services.GetRequiredService<CreateScheduleSlotHandler>();
        foreach (var dayOffset in new[] { 10, 12, 14 })
        {
            var startUtc = todayUtc.AddDays(dayOffset).AddHours(7);
            await create
                .HandleAsync(
                    new CreateScheduleSlotCommand(context.TenantId, RentedClassTitle, startUtc, startUtc.AddHours(1), 10, "Yin", CreatedByActorId: renterActor),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);

        var charges = (await services.GetRequiredService<IRentChargeRepository>().ListForLeaseAsync(context.TenantId, lease.Id, cancellationToken).ConfigureAwait(false))
            .OrderBy(c => c.RecordedAt).ToList();
        if (charges.Count != 3)
            throw new InvalidOperationException("seed.rent_charges_missing");

        await services.GetRequiredService<SettleRentChargeHandler>()
            .HandleAsync(new SettleRentChargeCommand(context.TenantId, charges[0].Id), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<WaiveRentChargeHandler>()
            .HandleAsync(new WaiveRentChargeCommand(context.TenantId, charges[1].Id, "Перше заняття — безкоштовно"), cancellationToken).ConfigureAwait(false);
    }

    // State 10 — photos (#9865, D52-P7). The pattern's filled forms — «Завантажити інше» / «Прибрати» on a single photo, the star cover and the order of a gallery, the frames,
    // the avatar in personal settings — cannot be measured on an empty stand, and a verification may not write to staging, so the stand carries them: an avatar and four gallery
    // photos for the teacher `vstand.active`, a logo and four gallery photos for the space. The assets are the seed's own (SeedAssets, ATTRIBUTION.md). Each part is made only while
    // it is empty, so a photo the stand's user later removes or replaces stays as they left it, and a second boot changes nothing.
    private static async Task EnsurePhotosAsync(Context context, FlowOSUser teacher, CancellationToken cancellationToken)
    {
        var services = context.Services;
        var uploads = services.GetRequiredService<MediaUploadService>();

        if (teacher.AvatarRef is null && SeedImages.Read(SeedImages.TeacherAvatars[0]) is { } avatar)
        {
            var actor = new PlatformActorId(teacher.Id);
            var avatarRef = await uploads.UploadAsync(avatar, MediaScope.ForPlatform(actor), cancellationToken).ConfigureAwait(false);
            teacher.SetAvatar(avatarRef.Key);
            var updated = await services.GetRequiredService<UserManager<FlowOSUser>>().UpdateAsync(teacher).ConfigureAwait(false);
            if (!updated.Succeeded)
                throw new InvalidOperationException("seed.avatar_not_saved");

            var addGalleryItem = services.GetRequiredService<AddGalleryItemHandler>();
            foreach (var file in SeedImages.GallerySlice(7, 4))
            {
                if (SeedImages.Read(file) is not { } image)
                    continue;
                var mediaRef = await uploads.UploadAsync(image, MediaScope.ForPlatform(actor), cancellationToken).ConfigureAwait(false);
                await addGalleryItem.HandleAsync(new AddGalleryItemCommand(actor, mediaRef), cancellationToken).ConfigureAwait(false);
            }
        }

        var tenant = await services.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(VerificationStandScenario.Slug, cancellationToken).ConfigureAwait(false);
        if (tenant is null || tenant.LogoRef is not null || tenant.Gallery.Count > 0)
            return;

        if (SeedImages.Read(SeedImages.SyntezLogo) is { } logo)
        {
            var logoRef = await uploads.UploadAsync(logo, MediaScope.ForPublicTenant(context.TenantId), cancellationToken).ConfigureAwait(false);
            await services.GetRequiredService<SetTenantLogoHandler>()
                .HandleAsync(new SetTenantLogoCommand(context.TenantId, logoRef.Key), cancellationToken).ConfigureAwait(false);
        }

        var addTenantGalleryItem = services.GetRequiredService<AddTenantGalleryItemHandler>();
        foreach (var file in SeedImages.GallerySlice(11, 4))
        {
            if (SeedImages.Read(file) is not { } image)
                continue;
            var mediaRef = await uploads.UploadAsync(image, MediaScope.ForPublicTenant(context.TenantId), cancellationToken).ConfigureAwait(false);
            await addTenantGalleryItem.HandleAsync(new AddTenantGalleryItemCommand(context.TenantId, mediaRef), cancellationToken).ConfigureAwait(false);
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
                    BookerIsSlotInstructor: false, SlotStartUtc: slot.StartUtc, SlotStatusIsBookingOpen: true)
                { Author = BookingAuthor.Person },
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
