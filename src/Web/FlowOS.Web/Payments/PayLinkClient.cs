// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Presentation;

namespace FlowOS.Web.Payments;

// #10670 (boards PayLinkClass / PayLinkFree / PayLinkQr) — «Посилання на оплату»: a link and a QR the studio hands to a payer. The two ways it is made are the ones the old page «Нова оплата» had,
// moved here so the sheet and nothing else makes them: a link for a CLASS (the booking or walk-in is resolved and the order is the one the roster's own «Оплата» uses), and a link for an AMOUNT
// with a description of the studio's own words («Без прив'язки», and a product: the product's name and price).
public interface IPayLinkClient
{
    Task<PayLinkResult> CreateForAmountAsync(TenantId tenantId, Guid clientId, string clientDisplayName, string description, long amountKopecks, string baseUri, CancellationToken cancellationToken);

    Task<PayLinkResult> CreateForClassAsync(
        TenantId tenantId, PlatformActorId actor, Guid clientId, CheckoutableOccurrenceDto occurrence, long amountKopecks, string baseUri, CancellationToken cancellationToken);

    /// <summary>#12056 — what this person's confirmed booking of the class still owes (a discounted first class owes less than the price), or null when there is no such booking
    /// with an order yet, so the sheet keeps the price. Reads only: it books nobody and opens no order.</summary>
    Task<long?> GetOwedForClassAsync(TenantId tenantId, PlatformActorId actor, Guid clientId, Guid slotId, CancellationToken cancellationToken);
}

// Exactly one of the three is set: a link (Checkout, with its QR when the provider has an address to encode), a plain outcome that needs no link (Info: the class is free, covered by a plan, or already paid), or a
// refusal (ErrorCode, a code the sheet words — a domain code or one of the class path's own).
public sealed record PayLinkResult(OnlineCheckoutResult? Checkout, QrCodeSvg? Qr, PayLinkInfo? Info, string? ErrorCode)
{
    public static PayLinkResult Linked(OnlineCheckoutResult checkout) => new(
        checkout,
        checkout.Provider == PaymentProvider.Monobank && !string.IsNullOrWhiteSpace(checkout.MonobankRedirectUrl) ? QrCodeSvg.Encode(checkout.MonobankRedirectUrl) : null,
        null,
        null);

    public static PayLinkResult Refused(string? code) => new(null, null, null, code ?? "pay_link.unexpected");

    public static PayLinkResult Plain(PayLinkInfo info) => new(null, null, info, null);
}

public enum PayLinkInfo { ClassFree, ClassCovered, AlreadyPaid }

public sealed class PayLinkClient : IPayLinkClient
{
    private readonly IPaymentAdminClient _payments;
    private readonly IClassCheckoutClient _classes;
    private readonly IWalkInPaymentClient _walkIns;
    private readonly IPublicOrigin _origin;
    private readonly TimeProvider _clock;

    public PayLinkClient(IPaymentAdminClient payments, IClassCheckoutClient classes, IWalkInPaymentClient walkIns, IPublicOrigin origin, TimeProvider clock)
    {
        _clock = clock;
        _payments = payments;
        _classes = classes;
        _walkIns = walkIns;
        _origin = origin;
    }

    public async Task<PayLinkResult> CreateForAmountAsync(
        TenantId tenantId, Guid clientId, string clientDisplayName, string description, long amountKopecks, string baseUri, CancellationToken cancellationToken)
    {
        if (amountKopecks <= 0)
            return PayLinkResult.Refused("pay_link.amount_required");

        var baseUrl = _origin.Origin(baseUri);
        // Both routes, not one derived from the other: LiqPay's carries `?tenantId=`, monobank's needs none (#5047).
        var orderNumber = $"CO-{_clock.GetUtcNow():yyyyMMdd}-{Guid.NewGuid():N}"[..18];
        var checkout = await _payments.GenerateCheckoutAsync(
            tenantId, clientId, orderNumber, amountKopecks, description,
            $"{baseUrl}/payments/callback?tenantId={tenantId.Value}", $"{baseUrl}/payments/mono/callback", $"{baseUrl}/me/feed?group=payments",
            clientDisplayName, cancellationToken).ConfigureAwait(false);

        return PayLinkResult.Linked(checkout);
    }

    public async Task<PayLinkResult> CreateForClassAsync(
        TenantId tenantId, PlatformActorId actor, Guid clientId, CheckoutableOccurrenceDto occurrence, long amountKopecks, string baseUri, CancellationToken cancellationToken)
    {
        var subjectResult = await _classes.ResolveSubjectAsync(tenantId, occurrence.SlotId, clientId, actor, cancellationToken).ConfigureAwait(false);
        if (subjectResult.Subject is not { } subject)
            return PayLinkResult.Refused(subjectResult.ErrorCode);

        var state = await _walkIns.RequestAsync(occurrence.SlotId, subject, actor, cancellationToken).ConfigureAwait(false);
        switch (state.Kind)
        {
            case WalkInPaymentKind.Free:
                return PayLinkResult.Plain(PayLinkInfo.ClassFree);
            case WalkInPaymentKind.Covered:
                return PayLinkResult.Plain(PayLinkInfo.ClassCovered);
            case WalkInPaymentKind.Settled:
                return PayLinkResult.Plain(PayLinkInfo.AlreadyPaid);
            case WalkInPaymentKind.Refused:
                return PayLinkResult.Refused(state.ErrorCode);
        }

        // The bare occurrence title, as self-booking passes it (#6453) — the payer sees the same words everywhere.
        var checkout = await _walkIns.OpenCheckoutAsync(
            occurrence.SlotId, subject, actor, amountKopecks, _origin.Origin(baseUri), cancellationToken, occurrence.Title).ConfigureAwait(false);

        return checkout.Checkout is null ? PayLinkResult.Refused(checkout.ErrorCode) : new PayLinkResult(checkout.Checkout, checkout.Qr, null, null);
    }

    public async Task<long?> GetOwedForClassAsync(TenantId tenantId, PlatformActorId actor, Guid clientId, Guid slotId, CancellationToken cancellationToken)
    {
        var subject = await _classes.FindBookingSubjectAsync(tenantId, slotId, clientId, cancellationToken).ConfigureAwait(false);
        return subject is { } booked
            ? await _walkIns.GetOutstandingAsync(slotId, booked, actor, cancellationToken).ConfigureAwait(false)
            : null;
    }
}
