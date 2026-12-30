using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSubject = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject;
using SlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Commands;
using ShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Crm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AttendanceClientId = FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using MembershipClientId = FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId;
using ShopClientId = FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId;

namespace FlowOS.Tests.Component;

// #7486 / DEC-277 item 5 — the outbox row of a real ClientsMerged reaches each module's step with the right tenant and the right two clients.
// The payload is produced by SERIALIZING THE REAL event, so a rename of one of its fields breaks this and not only the live drain.
public sealed class ClientsMergedMoveRowsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly CrmClientId Survivor = new(Guid.NewGuid());
    private static readonly CrmClientId Retired = new(Guid.NewGuid());
    private static readonly DateTimeOffset At = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Message() =>
        OutboxMessage.For(
            Tenant,
            typeof(ClientsMerged).FullName!,
            JsonSerializer.Serialize(new ClientsMerged(Tenant, Survivor, Retired, At, null)),
            At);

    [Fact]
    public async Task EachModulesStep_IsAskedForTheRetiredClientsRows_InTheRightTenant()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAllByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([]);
        // #12111 — the retired client holds an offer for a class the survivor is booked into: it is withdrawn and its seat offered onward.
        var offeredSlot = SlotId.New();
        var offer = WaitlistEntry.Join(
            Tenant, BookingSubject.OfClient(new BookingClientId(Retired.Value)), offeredSlot, bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: At.AddDays(30), nowUtc: At, bookerHasActiveBooking: false);
        Assert.True(offer.TryPromote(membershipValid: true, BookingId.New(), At.AddDays(30), At));
        bookings.HasActiveBookingForSlotByClientAsync(Tenant, new BookingClientId(Survivor.Value), offeredSlot, Arg.Any<CancellationToken>()).Returns(true);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([offer]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindOpenOrClosingByParticipantSubjectAsync(Arg.Any<TrustSubjectRef>(), Arg.Any<CancellationToken>()).Returns([]);
        var memberships = Substitute.For<IMembershipRepository>();
        memberships.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<MembershipClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAllByClientAsync(Arg.Any<TenantId>(), Arg.Any<MembershipClientId>(), Arg.Any<CancellationToken>()).Returns([]);

        var orders = Substitute.For<IOrderRepository>();
        orders.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>()).Returns([]);
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>()).Returns([]);
        var cards = Substitute.For<IStoredPaymentMethodRepository>();
        cards.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>()).Returns([]);
        // #12079 — the survivor is linked to an account: the moved rows go under the id the resolver gives, not under its client id.
        var survivorAccount = PaymentClientId.ForPlatformActor(new PlatformActorId(Guid.NewGuid()));
        var payer = Substitute.For<IPaymentPayerResolver>();
        payer.ResolveFromCrmClientAsync(Tenant, Survivor.Value, Arg.Any<CancellationToken>()).Returns(survivorAccount);
        var retiredOrder = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Retired.Value), "booking-r", 10_000, "class", At);
        orders.GetByClientAsync(PaymentClientId.ForCrmClient(Retired.Value), Arg.Any<CancellationToken>()).Returns([retiredOrder]);

        var shopOrders = Substitute.For<ShopOrderRepository>();
        shopOrders.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<ShopClientId>(), Arg.Any<CancellationToken>()).Returns([]);
        var enrollments = Substitute.For<IEnrollmentRepository>();
        enrollments.GetBySubjectAsync(Arg.Any<PlanOwner>(), Arg.Any<EnrollmentSubject>(), Arg.Any<CancellationToken>()).Returns([]);

        var subjects = Substitute.For<INotificationErasureStore>();
        subjects.GetBySubjectClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);
        var undelivered = Substitute.For<INotificationClientMergeStore>();
        undelivered.GetUndeliveredByRecipientAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<NotificationRequest>)[]);
        var actionItems = Substitute.For<IActionItemRepository>();
        actionItems.GetByRecipientAcrossTenantsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[]);

        var gamificationStore = Substitute.For<IGamificationClientMergeStore>();
        gamificationStore.GetAchievementsOfClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<Achievement>)[]);
        gamificationStore.GetPointsOfClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PointTransaction>)[]);
        gamificationStore.GetGrantsOfClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<RewardGrant>)[]);
        gamificationStore.GetVisitsOfClientAsync(Arg.Any<TenantId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<AttendedVisit>)[]);

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(bookings);
        services.AddSingleton(waitlist);
        services.AddSingleton(occurrences);
        services.AddSingleton(memberships);
        services.AddSingleton(purchases);
        services.AddSingleton(orders);
        services.AddSingleton(payments);
        services.AddSingleton(cards);
        services.AddSingleton(payer);
        services.AddSingleton(shopOrders);
        services.AddSingleton(gamificationStore);
        services.AddSingleton(Substitute.For<IAchievementRepository>());
        services.AddSingleton(Substitute.For<IPointTransactionRepository>());
        services.AddSingleton(Substitute.For<IRewardGrantRepository>());
        services.AddSingleton(Substitute.For<IAttendedVisitRepository>());
        services.AddSingleton(enrollments);
        services.AddSingleton(subjects);
        services.AddSingleton(undelivered);
        services.AddSingleton(actionItems);
        services.AddScoped<MoveBookingsOnClientsMergedHandler>();
        services.AddScoped<MoveWaitlistEntriesOnMergeHandler>();
        services.AddScoped<ResolveActionItemsHandler>();
        services.AddSingleton(new WaitlistSeatOfferer(new PromoteFromWaitlistHandler(waitlist, bookings), new GetClassAvailabilityQueryHandler(slots), bookings));
        services.AddScoped<ReassignAttendanceParticipantsOnClientsMergedHandler>();
        services.AddScoped<MoveMembershipsOnClientsMergedHandler>();
        services.AddSingleton(Substitute.For<IDiscountCouponRepository>());
        services.AddScoped<RepointPaymentRecordsOnClientsMergedHandler>();
        services.AddScoped<MoveShopOrdersOnClientsMergedHandler>();
        services.AddScoped<MoveEnrollmentsOnClientsMergedHandler>();
        services.AddScoped<MoveGamificationOnClientsMergedHandler>();
        services.AddScoped<MoveNotificationRecordsOnClientsMergedHandler>();
        await using var provider = services.BuildServiceProvider();

        await new ClientsMergedMoveRowsHandler(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<ClientsMergedMoveRowsHandler>.Instance)
            .HandleAsync(Message(), CancellationToken.None);

        await bookings.Received(1).FindAllByClientAsync(Tenant, new BookingClientId(Retired.Value), Arg.Any<CancellationToken>());
        // #12078 — the queue step runs after the bookings step, so the survivor's moved bookings count.
        await waitlist.Received(1).GetAllByClientAsync(Tenant, new BookingClientId(Retired.Value), Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            bookings.FindAllByClientAsync(Tenant, new BookingClientId(Retired.Value), Arg.Any<CancellationToken>());
            waitlist.GetAllByClientAsync(Tenant, new BookingClientId(Retired.Value), Arg.Any<CancellationToken>());
        });
        Assert.Equal(WaitlistStatus.Removed, offer.Status);
        await slots.Received(1).FindAsync(new ScheduleSlotId(offeredSlot.Value), Tenant, Arg.Any<CancellationToken>());
        // The offer's «take the seat» item is closed at the merge, while it is still the retired client's — the notifications step moves it later.
        await actionItems.Received(1).GetOpenBySubjectAsync(
            ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, offeredSlot.Value, RecipientRef.ForClient(Retired.Value).ToString(), Arg.Any<CancellationToken>());
        await occurrences.Received(1).FindOpenOrClosingByParticipantSubjectAsync(TrustSubjectRef.From(Tenant, new AttendanceClientId(Retired.Value)), Arg.Any<CancellationToken>());
        await memberships.Received(1).GetByClientAsync(Tenant, new MembershipClientId(Retired.Value), 0, int.MaxValue, Arg.Any<CancellationToken>());
        await purchases.Received(1).FindAllByClientAsync(Tenant, new MembershipClientId(Retired.Value), Arg.Any<CancellationToken>());
        await orders.Received(1).GetByClientAsync(PaymentClientId.ForCrmClient(Retired.Value), Arg.Any<CancellationToken>());
        Assert.Equal(survivorAccount, retiredOrder.ClientId);
        await payments.Received(1).GetByClientAsync(PaymentClientId.ForCrmClient(Retired.Value), Arg.Any<CancellationToken>());
        await cards.Received(1).GetByClientAsync(Tenant, PaymentClientId.ForCrmClient(Retired.Value), Arg.Any<CancellationToken>());
        await shopOrders.Received(1).GetByClientAsync(Tenant, new ShopClientId(Retired.Value), Arg.Any<CancellationToken>());
        await subjects.Received().GetBySubjectClientAsync(Tenant, Retired.Value, Arg.Any<int>(), Arg.Any<CancellationToken>());
        await undelivered.Received(1).GetUndeliveredByRecipientAsync(Tenant, RecipientRef.ForClient(Retired.Value).ToString(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        await actionItems.Received(1).GetByRecipientAcrossTenantsAsync(RecipientRef.ForClient(Retired.Value).ToString(), Arg.Any<CancellationToken>());
        await gamificationStore.Received(1).GetPointsOfClientAsync(Tenant, Retired.Value, Arg.Any<CancellationToken>());
        // The order the points reversal depends on: the points are moved BEFORE a duplicate enrolment is withdrawn.
        Received.InOrder(() =>
        {
            gamificationStore.GetPointsOfClientAsync(Tenant, Retired.Value, Arg.Any<CancellationToken>());
            enrollments.GetBySubjectAsync(PlanOwner.Studio(Tenant), EnrollmentSubject.OfClient(Retired.Value), Arg.Any<CancellationToken>());
        });
        await enrollments.Received(1).GetBySubjectAsync(PlanOwner.Studio(Tenant), EnrollmentSubject.OfClient(Retired.Value), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadablePayload_IsLoud_NotSkipped()
    {
        var message = OutboxMessage.For(Tenant, typeof(ClientsMerged).FullName!, "{}", At);
        await using var provider = new ServiceCollection().BuildServiceProvider();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ClientsMergedMoveRowsHandler(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<ClientsMergedMoveRowsHandler>.Instance)
                .HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.clients_merged_unreadable", ex.Message);
    }
}
