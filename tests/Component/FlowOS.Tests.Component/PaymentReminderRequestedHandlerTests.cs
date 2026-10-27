using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7329 (A7) - the host pressed «Нагадати»: the payer is told once. PaymentReminderRequested only announces the request; this turns it into the
// message - to the payer, for a booking that is still held, with the amount still owed - and refuses to message anyone about a booking that is gone.
public sealed class PaymentReminderRequestedHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _bookingGuid = Guid.NewGuid();
    private readonly Guid _slotGuid = Guid.NewGuid();
    private readonly List<NotificationRequest> _requests = [];

    private (PaymentReminderRequestedHandler Handler, IBookingRepository Bookings) Build(bool duplicate = false)
    {
        var bookings = Substitute.For<IBookingRepository>();
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(duplicate);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _requests.Add(ci.ArgAt<NotificationRequest>(0));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (new PaymentReminderRequestedHandler(bookings, request, NullLogger<PaymentReminderRequestedHandler>.Instance), bookings);
    }

    private void Holds(IBookingRepository bookings, bool confirmed = true, bool cancelled = false)
    {
        var booking = Booking.Create(
            Studio, new BookingClientId(Guid.NewGuid()), new BookingSlotId(_slotGuid),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddDays(2), nowUtc: Now);
        if (confirmed)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        if (cancelled)
            booking.Cancel(Now, Now.AddDays(2), TimeSpan.FromHours(24), "client_request");
        bookings.FindAsync(Arg.Any<BookingBookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(booking);
    }

    private PaymentReminderRequested Asked(PaymentClientId? client = null, string? subject = null, DateTimeOffset? at = null) =>
        new(Studio, OrderId.New(), client ?? PaymentClientId.ForCrmClient(Guid.NewGuid()),
            subject ?? $"booking-{_bookingGuid}", 30000, PlatformActorId.New(), at ?? Now);

    private static OutboxMessage Message(PaymentReminderRequested e) =>
        OutboxMessage.For(Studio, typeof(PaymentReminderRequested).FullName!, JsonSerializer.Serialize(e), Now);

    [Fact]
    public async Task APayerOfAHeldBooking_IsTold_WithTheAmountAndTheClassToOpen()
    {
        var (handler, bookings) = Build();
        Holds(bookings);
        var crm = Guid.NewGuid();

        await handler.HandleAsync(Message(Asked(client: PaymentClientId.ForCrmClient(crm))), default);

        var sent = Assert.Single(_requests);
        Assert.Equal(NotificationChannel.Email, sent.Channel);
        Assert.Equal(PaymentReminderRequestedHandler.TemplateKey, sent.TemplateKey);
        Assert.Equal(RecipientRef.ForClient(crm).ToString(), sent.RecipientRef);
        Assert.Equal($"/me/event/{_slotGuid}", sent.Parameters[NotificationParameterKeys.TargetRoute]);
        Assert.True(sent.Parameters.ContainsKey("Price"));
    }

    [Fact]
    public async Task APlatformActorPayer_IsAddressedAsAnActor()
    {
        var (handler, bookings) = Build();
        Holds(bookings);
        var actor = Guid.NewGuid();

        await handler.HandleAsync(Message(Asked(client: PaymentClientId.ForPlatformActor(new PlatformActorId(actor)))), default);

        Assert.Equal(RecipientRef.ForActor(actor).ToString(), Assert.Single(_requests).RecipientRef);
    }

    [Fact]
    public async Task ACancelledBooking_IsNotMessagedAbout_ThereIsNothingLeftToPayFor()
    {
        var (handler, bookings) = Build();
        Holds(bookings, cancelled: true);

        await handler.HandleAsync(Message(Asked()), default);

        Assert.Empty(_requests);
    }

    [Fact]
    public async Task ABookingThatIsGone_IsNotMessagedAbout()
    {
        var (handler, bookings) = Build();
        bookings.FindAsync(Arg.Any<BookingBookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((Booking?)null);

        await handler.HandleAsync(Message(Asked()), default);

        Assert.Empty(_requests);
    }

    [Fact]
    public async Task AnOrderThatIsNotABooking_IsIgnored()
    {
        var (handler, bookings) = Build();
        Holds(bookings);

        await handler.HandleAsync(Message(Asked(subject: $"membership-{Guid.NewGuid()}")), default);

        Assert.Empty(_requests);
    }

    [Fact]
    public async Task ARedeliveryOfTheSameRequest_IsRefusedAsADuplicate_AndIsNotAnError()
    {
        var (handler, bookings) = Build(duplicate: true);
        Holds(bookings);

        await handler.HandleAsync(Message(Asked()), default);

        Assert.Empty(_requests);
    }

    // The correlation key is the order and the instant of the request: a request a day later is a new message, the same request redelivered is not.
    [Fact]
    public async Task TwoRequestsADayApart_AreTwoMessages()
    {
        var (handler, bookings) = Build();
        Holds(bookings);
        var first = Asked(at: Now);
        var second = first with { OccurredAt = Now.AddDays(1) };

        await handler.HandleAsync(Message(first), default);
        await handler.HandleAsync(Message(second), default);

        Assert.Equal(2, _requests.Count);
        Assert.NotEqual(_requests[0].CorrelationKey, _requests[1].CorrelationKey);
    }
}
