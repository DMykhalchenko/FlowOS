// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Notifications;

/// <summary>
/// DEC-297 D33-B1 / #10532 — a guest who PAID for a booking gets its personal link by SMS, and only then: an unpaid booking has none (an SMS costs
/// money, DEC-122 item 5), and the text names nothing but the link.
/// </summary>
/// <remarks>
/// <para>The link is the token the guest already holds on screen and in the calendar event, so it cannot be reissued (that would retire it). The token
/// was kept sealed on the booking when the guest went to the checkout (<c>Booking.PaidLinkSealedToken</c>); this handler opens it, sends, and
/// ERASES it. That is also what makes a repeated delivery or a second payment send nothing: with no sealed copy there is nothing to send.</para>
/// <para>It sends nothing, silently, when the booking is not a guest's (no sealed copy), the guest left no phone, the phone was never confirmed
/// (nobody proved the number is theirs), or the SMS channel is not configured. In each case the copy is erased all the same. A provider that cannot
/// send right now does not make the outbox retry: the link is on the guest's screen, and a retry loop is a bill.</para>
/// </remarks>
public abstract class PaidGuestBookingLinkSmsHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;

    protected PaidGuestBookingLinkSmsHandler(IServiceScopeFactory scopeFactory, ILogger logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload);
        if (payload?.TenantId is null || payload.PaymentId is null || payload.OrderId is null)
            throw new InvalidOperationException("outbox.paid_guest_booking_link_unreadable");

        if (!BookingPaymentOrderId.TryParseBookingId(payload.OrderId, out var bookingId))
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenantId = new TenantId(payload.TenantId.Value);

        var payment = await sp.GetRequiredService<IPaymentRepository>()
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (payment is not { Kind: SettlementKind.Charge })
            return;

        var bookings = sp.GetRequiredService<IBookingRepository>();
        var booking = await bookings.FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        if (booking?.PaidLinkSealedToken is not { } sealedToken)
            return;

        var phone = await ConfirmedPhoneAsync(sp, booking, tenantId, cancellationToken).ConfigureAwait(false);
        if (phone is not null && sp.GetRequiredService<ISmsChannelAvailability>().IsConfigured)
            await SendAsync(sp, phone, sealedToken, bookingId, cancellationToken).ConfigureAwait(false);

        booking.ForgetPaidLinkToken();
        await bookings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> ConfirmedPhoneAsync(
        IServiceProvider sp, FlowOS.Modules.Booking.Domain.Entities.Booking booking, TenantId tenantId, CancellationToken cancellationToken)
    {
        if (booking.SubjectKind != BookingSubjectKind.Client)
            return null;

        var client = await sp.GetRequiredService<IClientRepository>()
            .FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.ClientId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        return client is { IsPhoneUnconfirmed: false } && AccountPhoneKey.TryCreate(client.Phone, out var key) ? key.Value : null;
    }

    private async Task SendAsync(IServiceProvider sp, string phone, string sealedToken, Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            var token = sp.GetRequiredService<IDataProtectionProvider>().CreateProtector(BookingPersonalLinkClient.SealPurpose).Unprotect(sealedToken);
            var origin = PublicOrigin.Configured(sp.GetRequiredService<IConfiguration>());
            var text = SmsTemplates.PaidBookingLink($"{origin}/b/{token}");

            var sent = await sp.GetRequiredService<ISmsSender>().SendAsync(new SmsMessage(phone, text), cancellationToken).ConfigureAwait(false);
            if (!sent)
                _logger.LogWarning("The SMS with the link of paid guest booking {BookingId} could not be sent now; it is not retried.", bookingId);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "The SMS with the link of paid guest booking {BookingId} could not be sent; it is not retried.", bookingId);
        }
    }

    private sealed record SettlementPayload(GuidValue? TenantId, GuidValue? PaymentId, string? OrderId);

    private sealed record GuidValue(Guid Value);
}

public sealed class PaidGuestBookingLinkSmsOnPaymentCompletedHandler(IServiceScopeFactory scopeFactory, ILogger<PaidGuestBookingLinkSmsOnPaymentCompletedHandler> logger)
    : PaidGuestBookingLinkSmsHandler(scopeFactory, logger)
{
    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!;
}

public sealed class PaidGuestBookingLinkSmsOnMonobankPaymentCompletedHandler(IServiceScopeFactory scopeFactory, ILogger<PaidGuestBookingLinkSmsOnMonobankPaymentCompletedHandler> logger)
    : PaidGuestBookingLinkSmsHandler(scopeFactory, logger)
{
    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
