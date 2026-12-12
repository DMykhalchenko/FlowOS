// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Web.Booking;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using PaymentOrderId = FlowOS.Modules.Payments.Domain.ValueObjects.OrderId;

namespace FlowOS.Tests.Component;

// DEC-297 D33-B1 / #10532 — the SMS with the link of a PAID guest booking carries the token the guest already holds, sends once, and erases its sealed copy.
public sealed class PaidGuestBookingLinkSmsHandlerTests
{
    private const string Token = "guest-token-0123456789";
    private const string Origin = "https://flowos.test";

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private readonly IDataProtector _sealer = new EphemeralDataProtectionProvider().CreateProtector(BookingPersonalLinkClient.SealPurpose);
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly ISmsSender _sms = Substitute.For<ISmsSender>();
    private readonly ISmsChannelAvailability _availability = Substitute.For<ISmsChannelAvailability>();

    public PaidGuestBookingLinkSmsHandlerTests()
    {
        _availability.IsConfigured.Returns(true);
        _sms.SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private (PaidGuestBookingLinkSmsOnPaymentCompletedHandler Handler, BookingAggregate Booking, OutboxMessage Message) AGuestBooking(
        string? phone = "+380671112233", bool phoneUnconfirmed = false, bool keepToken = true, string? orderIdOverride = null)
    {
        var client = Client.Create(
            Studio, "Олена", "Коваль", email: null, phone: phone, gdprConsentGiven: true,
            lastNameOptional: true, origin: ClientOrigin.Guest, phoneUnconfirmed: phoneUnconfirmed);
        var booking = BookingAggregate.Create(
            Studio, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(client.Id.Value), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.IssuePersonalLink(BookingPersonalLink.Hash(Token));
        if (keepToken)
            booking.KeepPaidLinkToken(_sealer.Protect(Token));

        var order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(client.Id.Value), BookingPaymentOrderId.For(booking.Id.Value), 50000, "Yoga class", Now);
        var payment = Payment.Create(Studio, order.Id, PaymentClientId.ForCrmClient(client.Id.Value), Guid.NewGuid().ToString(), 50000, "Yoga class");
        payment.MarkCompleted("callback", Now);

        _bookings.FindAsync(booking.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BookingAggregate?>(booking));
        _clients.FindAsync(client.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Client?>(client));
        _payments.FindAsync(payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(payment));

        var services = new ServiceCollection();
        services.AddSingleton(_bookings);
        services.AddSingleton(_clients);
        services.AddSingleton(_payments);
        services.AddSingleton(_sms);
        services.AddSingleton(_availability);
        services.AddSingleton<IDataProtectionProvider>(new SingleProtectorProvider(_sealer));
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Account:BaseUrl"] = Origin + "/" }).Build());
        var provider = services.BuildServiceProvider();

        var handler = new PaidGuestBookingLinkSmsOnPaymentCompletedHandler(
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PaidGuestBookingLinkSmsOnPaymentCompletedHandler>.Instance);
        var orderId = orderIdOverride ?? BookingPaymentOrderId.For(booking.Id.Value);
        var message = OutboxMessage.For(
            null, typeof(PaymentCompleted).FullName!, JsonSerializer.Serialize(new PaymentCompleted(Studio, payment.Id, orderId, Now)), Now);
        return (handler, booking, message);
    }

    [Fact]
    public async Task APaidGuestBooking_GetsTheLinkTheyAlreadyHold_AndTheSealedCopyIsErased()
    {
        var (handler, booking, message) = AGuestBooking();

        await handler.HandleAsync(message, CancellationToken.None);

        var sent = Assert.Single(_sms.ReceivedCalls().Select(c => c.GetArguments()[0]).OfType<SmsMessage>());
        Assert.Equal("+380671112233", sent.To);
        Assert.Contains($"{Origin}/b/{Token}", sent.Text);
        Assert.Null(booking.PaidLinkSealedToken);
        Assert.Equal(BookingPersonalLink.Hash(Token), booking.PersonalLinkHash);
        await _bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARepeatedDelivery_SendsNoSecondMessage()
    {
        var (handler, _, message) = AGuestBooking();

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.Received(1).SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("+380671112233", true)]
    public async Task WithoutAConfirmedPhone_NothingIsSent_AndTheCopyIsErased(string? phone, bool unconfirmed)
    {
        var (handler, booking, message) = AGuestBooking(phone, unconfirmed);

        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        Assert.Null(booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task WithTheSmsChannelOff_NothingIsSent_AndTheCopyIsErased()
    {
        _availability.IsConfigured.Returns(false);
        var (handler, booking, message) = AGuestBooking();

        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        Assert.Null(booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task AProviderThatCannotSendNow_DoesNotMakeTheOutboxRetry()
    {
        _sms.SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>()).Returns(false);
        var (handler, booking, message) = AGuestBooking();

        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.Received(1).SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        Assert.Null(booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task ABookingThatKeptNoToken_AnAccountHoldersBooking_SendsNothing()
    {
        var (handler, _, message) = AGuestBooking(keepToken: false);

        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        await _bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APaymentOfSomethingElse_IsNotABooking_SendsNothing()
    {
        var (handler, booking, message) = AGuestBooking(orderIdOverride: "membership-" + Guid.NewGuid());

        await handler.HandleAsync(message, CancellationToken.None);

        await _sms.DidNotReceive().SendAsync(Arg.Any<SmsMessage>(), Arg.Any<CancellationToken>());
        Assert.NotNull(booking.PaidLinkSealedToken);
    }

    [Fact]
    public async Task AnUnreadablePayload_IsRefused_NotSilentlySkipped()
    {
        var (handler, _, _) = AGuestBooking();
        var unreadable = OutboxMessage.For(null, typeof(PaymentCompleted).FullName!, "{}", Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(unreadable, CancellationToken.None));
    }

    private sealed class SingleProtectorProvider(IDataProtector protector) : IDataProtectionProvider
    {
        public IDataProtector CreateProtector(string purpose) =>
            purpose == BookingPersonalLinkClient.SealPurpose ? protector : throw new InvalidOperationException("an unexpected purpose: " + purpose);
    }
}
