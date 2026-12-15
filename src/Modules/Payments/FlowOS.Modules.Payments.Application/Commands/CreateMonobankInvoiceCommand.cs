// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record CreateMonobankInvoiceCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string WebHookUrl,
    string RedirectUrl,
    bool SaveCard = false,
    string? WalletId = null,
    string? ClientDisplayName = null,
    // #5884 / DEC-094 rule 1 — the event's owner, mirroring GenerateLiqPayCheckoutCommand.Payee. Used only
    // when no order exists yet under this reference; null keeps the venue, which is right for the
    // tenant-admin charge endpoint (the only caller that has no event owner to name).
    ConnectionOwner? Payee = null,
    // D52-X66b (#12216) — false when the payer cannot pay on site instead (a class whose policy is Required, a membership with no on-site way): such a
    // payment is never refused at the monthly online limit, it goes through and is counted past it. True for every caller that offers an on-site way.
    bool OnSiteAlternative = true);

public sealed record MonobankInvoiceResult(string PageUrl, Guid PaymentId, string InvoiceId);

public sealed class CreateMonobankInvoiceHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;
    private readonly IMonobankApiClient _api;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly IProEntitlementQuery _entitlements;
    private readonly OnlinePaymentQuota? _onlineQuota;

    public CreateMonobankInvoiceHandler(
        IPaymentRepository repository, OrderProvisioner orders, IMonobankApiClient api,
        IPaymentProviderCredentialResolver credentialResolver,
        IPaymentProviderConnectionRepository connections, IProEntitlementQuery entitlements,
        OnlinePaymentQuota? onlineQuota = null)
    {
        _repository = repository;
        _orders = orders;
        _api = api;
        _credentialResolver = credentialResolver;
        _connections = connections;
        _entitlements = entitlements;
        _onlineQuota = onlineQuota;
    }

    public async Task<MonobankInvoiceResult> HandleAsync(CreateMonobankInvoiceCommand command, CancellationToken cancellationToken)
    {
        // #5885 — the same gate GenerateLiqPayCheckoutHandler applies (#4564, DEC-094 rule 3/7, DEC-099): a
        // lapsed payee cannot open a NEW obligation on this rail either, while an order that already exists
        // stays payable so the client is not stranded. The payee is the existing order's own, else the
        // venue — the fallback EnsureAsync below provisions a first-time order under.
        var existingOrder = await _orders.FindAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        var payee = existingOrder?.Payee ?? ConnectionOwner.Studio(command.TenantId);
        if (await MustCheckOnlineChargeAsync(existingOrder, command.TenantId, cancellationToken).ConfigureAwait(false))
            await EnsureNewOnlineOrderAllowedAsync(payee, command.OnSiteAlternative, cancellationToken).ConfigureAwait(false);

        var order = await _orders
            // #4544 — an order that already exists keeps the payee it was created with (the event's owner,
            // for a booking). The command's payee applies only to an order this call is the first to
            // provision — a booking paid before OrderOnBookingConfirmedHandler has drained (#5884); without
            // it the invoice was minted on the venue's token and the order pinned to the venue for good.
            .EnsureAsync(command.TenantId, command.Payee ?? ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        // #5582 — refuse only a LIVE attempt under THIS subject ref, mirroring GenerateLiqPayCheckoutHandler
        // (#3655). Before this, the guard blocked on ANY row ever created for command.OrderId regardless of
        // its status: once a checkout window was opened and abandoned, PaymentExpiryWorker's 24h reaper
        // flipped the row to Expired, but the next attempt still found it via FindByProviderOrderRefAsync
        // and threw order_id_exists forever — the booking could never be paid again without a manual DB
        // cancel+void. A retry now mints its own provider-facing reference instead of colliding with the
        // abandoned row.
        var existingAttempts = await _repository.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        var mostRecentAttempt = existingAttempts.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, command.OrderId));
        if (mostRecentAttempt is { Status: PaymentStatus.Pending })
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderIdExists);

        // #5880 — the same balance guard as GenerateLiqPayCheckoutHandler (#3443), which this rail never had:
        // an already-settled order and a charge above what is owed both refuse before any invoice is minted.
        order.EnsureChargeable(command.AmountKopecks, existingAttempts.Select(SettlementLine.From));

        var providerOrderRef = mostRecentAttempt is null
            ? command.OrderId
            : LiqPayAttemptReference.NewRetryRef(command.OrderId);

        // #4605 — the invoice is minted BEFORE anything is written. The row used to come first, so a
        // response that never arrived (timeout, cancellation, a crash before the second save) left a
        // Pending row with no invoice id on a credential monobank had not yet proven — a row that
        // satisfies neither half of the blocking predicate since #4601, while a live invoice is
        // outstanding at the provider. Minting first removes both that case and its mirror, a token
        // monobank REFUSES stranding a row that never carried a hryvnia: a refusal or a lost response
        // now leaves nothing behind, because nothing has been written yet. Everything after this line
        // is local state committed in one transaction (INV-PAY-012).
        //
        // Two costs, named here rather than left to be re-derived from an incident:
        //
        // 1. A duplicate OrderId submitted twice INSIDE the round trip: both callers pass the existence
        //    check above and both mint, and the loser's insert then fails on uq_payments_tenant_order_id,
        //    leaving an unreachable invoice to expire unpaid. That is money NOT taken, against money
        //    taken and invisible — the trade the issue asks for. The loser's DbUpdateException surfaces
        //    as a 500 rather than `payment.order_id_exists`; that was already true of this race before
        //    the reorder (both callers reached SaveChanges), but the window it needs is now a network
        //    round trip instead of microseconds. FIXED IN #4612: the commit answers through
        //    TrySaveChangesAsync, so the loser now gets `payment.order_id_exists` like the sequential
        //    case. The unreachable invoice is unchanged and remains the accepted cost — money not taken,
        //    against money taken and invisible.
        // 2. No Pending row exists WHILE the invoice is being minted, so for the length of that call a
        //    rotate/disconnect is no longer blocked — on a PROVEN credential the old row blocked it for
        //    the whole round trip. Strictly narrower than the hole being closed: this window is one call
        //    long and ends with either a row carrying the invoice id or nothing at all, where the old
        //    one stayed open until the invoice expired at monobank.
        //
        // #4544 — the order's payee (DEC-094 rule 1), which is the event's owner and not the venue it
        // happens in.
        var credential = await _credentialResolver.ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        var (invoiceId, pageUrl) = await _api.CreateInvoiceAsync(
            command.AmountKopecks, command.Description, providerOrderRef,
            command.WebHookUrl, command.RedirectUrl, credential.PlaintextCredential,
            command.SaveCard, command.WalletId, cancellationToken).ConfigureAwait(false);

        var payment = Payment.Create(command.TenantId, order.Id, order.PayerFor(command.ClientId), providerOrderRef,
            command.AmountKopecks, command.Description, provider: PaymentProvider.Monobank,
            clientDisplayName: command.ClientDisplayName);
        payment.AttachMonobankInvoice(new MonobankInvoiceId(invoiceId), pageUrl, DateTimeOffset.UtcNow);
        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // monobank accepted the tenant's own token, which is what earns LastVerifiedAt (#3388). No row
        // means the credential came from the platform-wide dev fallback (ADR-0009), which belongs to no
        // tenant connection — nothing to stamp.
        var connection = await _connections
            // #4544 — the same party whose token monobank just accepted, so the stamp lands on the rail
            // that took the money.
            // #4605 — CancellationToken.None, deliberately, for every call PAST the mint. `cancellationToken`
            // is the request's own RequestAborted, and a client that drops on a mobile network mid-checkout
            // is ordinary; honouring it here would abandon the write for an invoice monobank has already
            // minted, leaving it live at the provider with no local row — invisible to INV-PAY-012 and
            // silently ignored by ProcessMonobankCallbackHandler, which returns on an invoice id it cannot
            // find. Reordering the mint earlier is what makes that state reachable at all, so the reorder
            // owns the fix. The work left after the provider call is bounded and local.
            .FindAsync(order.Payee, PaymentProvider.Monobank, CancellationToken.None)
            .ConfigureAwait(false);

        // #4612 — the existence check at the top of this handler is a read, and two callers for the same
        // OrderId can both pass it and both arrive here. The loser trips uq_payments_tenant_order_id, and
        // before this it escaped as a DbUpdateException the endpoint had nothing to do with: an unhandled
        // 500. It now gets the answer the sequential case gets. The try is on the SAVE, not on the add.
        if (!await _repository.TrySaveChangesAsync(payment, CancellationToken.None).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderIdExists);

        // AUD-PAYM-028 (#9069) — the stamp used to ride the payment's commit. The connection now has a row version, so a stamp that
        // lost a race with another writer of the row would fail the commit of an invoice monobank has already minted; it is written
        // after the payment, on its own, and a lost race drops only the stamp (the same shape as the callback paths).
        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
        {
            connection.MarkVerified(DateTimeOffset.UtcNow);
            await _connections.TrySaveVerificationStampAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return new MonobankInvoiceResult(pageUrl, payment.Id.Value, invoiceId);
    }

    // The ORDER PAYEE's entitlement (DEC-094 rule 7), not the tenant's — a practitioner-owned connection
    // (DEC-095) has no tenant to read.
    // D52-X66 / DEC-433 (#12216) — which charges are checked. Flag off: only a brand-new order (the Pro gate, unchanged). Flag on: every order that has
    // no online attempt yet, so the limit holds for an order the outbox provisioned before anyone paid; an order with one is a started payment.
    private async Task<bool> MustCheckOnlineChargeAsync(Order? existingOrder, TenantId tenant, CancellationToken cancellationToken)
    {
        if (existingOrder is null)
            return true;

        if (_onlineQuota is not { LimitsOn: true })
            return false;

        var attempts = await _repository.GetByOrderAsync(existingOrder.Id, tenant, cancellationToken).ConfigureAwait(false);
        return !attempts.Any(OnlinePaymentQuota.IsOnlineAttempt);
    }

    // D52-X66 / DEC-433 (#12216) — the quota answers both ways: with Release.Platform.ProLimits off it is the Pro gate above, on it is the monthly
    // online-payment limit. A handler built without one (the test doubles that predate it) keeps the Pro gate.
    private async Task EnsureNewOnlineOrderAllowedAsync(ConnectionOwner payee, bool onSiteAlternative, CancellationToken cancellationToken)
    {
        if (_onlineQuota is not null)
        {
            await _onlineQuota.EnsureNewOnlineOrderAllowedAsync(payee, onSiteAlternative, cancellationToken).ConfigureAwait(false);
            return;
        }

        var isPro = payee.Kind == ConnectionOwnerKind.Studio
            ? await _entitlements.IsProAsync(new TenantId(payee.Id), cancellationToken).ConfigureAwait(false)
            : await _entitlements.IsProAsync(new PlatformActorId(payee.Id), cancellationToken).ConfigureAwait(false);
        if (!isPro)
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
    }
}
