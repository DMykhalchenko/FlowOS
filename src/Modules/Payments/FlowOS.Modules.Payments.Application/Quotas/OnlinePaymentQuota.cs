// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Quotas;

// D52-X66 / DEC-433 (#12216) — the online-payment limit that replaces the Pro-only gate on a NEW online order. Platform states the limit
// (QuotaKind.OnlinePaymentsPerMonth) and counts nothing; Payments owns what is counted: the payee's online charges taken this month.
//
// The ONE read of «may this payee take another online payment»: the refusal at a new order on both rails and, in the next layer, the counter in
// «Оплата» and the choice of a payment method all go through it. With Release.Platform.ProLimits off it answers exactly as the gate it replaces:
// a payee without Pro may not open a new online order.
public sealed class OnlinePaymentQuota
{
    private readonly IPaymentRepository _payments;
    private readonly IReleaseFlagGate _flags;
    private readonly IProEntitlementQuery _entitlements;
    private readonly IPlanQuotaQuery _quota;
    private readonly IPaymentsTimeZone _zone;
    private readonly TimeProvider _clock;

    public OnlinePaymentQuota(
        IPaymentRepository payments, IReleaseFlagGate flags, IProEntitlementQuery entitlements, IPlanQuotaQuery quota,
        IPaymentsTimeZone zone, TimeProvider clock)
    {
        _payments = payments;
        _flags = flags;
        _entitlements = entitlements;
        _quota = quota;
        _zone = zone;
        _clock = clock;
    }

    public bool LimitsOn => _flags.IsEnabled(ReleaseFlags.PlatformProLimits);

    // The payee is the ORDER's (DEC-094 rules 3/7): the studio or the teacher who is paid, never «Pro if either».
    public async Task<OnlinePaymentQuotaReading> ReadAsync(ConnectionOwner payee, CancellationToken cancellationToken)
    {
        var (from, to) = MonthOf(_clock.GetUtcNow(), _zone.Zone);
        var resetsOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(to, _zone.Zone).DateTime);
        var limit = payee.Kind == ConnectionOwnerKind.Studio
            ? await _quota.LimitAsync(new TenantId(payee.Id), QuotaKind.OnlinePaymentsPerMonth, cancellationToken).ConfigureAwait(false)
            : await _quota.LimitAsync(new PlatformActorId(payee.Id), QuotaKind.OnlinePaymentsPerMonth, cancellationToken).ConfigureAwait(false);

        if (limit is null)
            return new OnlinePaymentQuotaReading(null, 0, to, resetsOn);

        var used = await _payments.CountOnlineTakenByPayeeInWindowAsync(payee, from, to, cancellationToken).ConfigureAwait(false);
        return new OnlinePaymentQuotaReading(limit, used, to, resetsOn);
    }

    // An online attempt already made on the order: a charge on monobank or LiqPay, whatever became of it. That is what «started» means in DEC-433
    // item 4 — not an order that merely exists, because booking, shop and membership orders are provisioned from the outbox before anyone pays.
    public static bool IsOnlineAttempt(Payment payment) =>
        payment.Kind == SettlementKind.Charge && payment.Provider is PaymentProvider.Monobank or PaymentProvider.LiqPay;

    // With the flag off: the Pro gate on a NEW order. With it on: the monthly limit, for any order with no online attempt yet (the caller decides
    // that with IsOnlineAttempt) — a started payment always completes, so online orders started side by side may take a month past the limit.
    // D52-X66b: a payer with no on-site alternative (onSiteAlternative false) is never refused at the limit — the space chose prepayment and its terms
    // are not changed silently; the payment is counted past the limit, and «Оплата» shows the overshoot.
    public async Task EnsureNewOnlineOrderAllowedAsync(ConnectionOwner payee, bool onSiteAlternative, CancellationToken cancellationToken)
    {
        if (!LimitsOn)
        {
            if (!await IsProAsync(payee, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
            return;
        }

        if (!onSiteAlternative)
            return;

        var reading = await ReadAsync(payee, cancellationToken).ConfigureAwait(false);
        if (reading.IsReached)
            throw new InvalidOperationException(DomainErrorCodes.Platform.QuotaExceededOnlinePayments);
    }

    private Task<bool> IsProAsync(ConnectionOwner payee, CancellationToken cancellationToken) =>
        payee.Kind == ConnectionOwnerKind.Studio
            ? _entitlements.IsProAsync(new TenantId(payee.Id), cancellationToken)
            : _entitlements.IsProAsync(new PlatformActorId(payee.Id), cancellationToken);

    // The local calendar month of an instant, as [From, To) instants. Local dates do the arithmetic, so a month that holds a clock change still ends
    // where the next one begins.
    private static (DateTimeOffset From, DateTimeOffset To) MonthOf(DateTimeOffset instant, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone).DateTime;
        var first = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return (MidnightUtc(first, zone), MidnightUtc(first.AddMonths(1), zone));
    }

    private static DateTimeOffset MidnightUtc(DateTime localDate, TimeZoneInfo zone)
    {
        var local = localDate;
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
