// SPDX-License-Identifier: Apache-2.0
using System.Linq;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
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
    string? ClientDisplayName = null);

public sealed record MonobankInvoiceResult(string PageUrl, Guid PaymentId, string InvoiceId);

public sealed class CreateMonobankInvoiceHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;
    private readonly IMonobankApiClient _api;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly IPaymentProviderConnectionRepository _connections;

    public CreateMonobankInvoiceHandler(
        IPaymentRepository repository, OrderProvisioner orders, IMonobankApiClient api,
        IPaymentProviderCredentialResolver credentialResolver,
        IPaymentProviderConnectionRepository connections)
    {
        _repository = repository;
        _orders = orders;
        _api = api;
        _credentialResolver = credentialResolver;
        _connections = connections;
    }

    public async Task<MonobankInvoiceResult> HandleAsync(CreateMonobankInvoiceCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders
            // #4544 — an order that already exists keeps the payee it was created with (the event's owner,
            // for a booking). Studio(...) is only the fallback for an order this call is the first to
            // provision, which on this rail is a tenant-admin charge and is the venue's by definition.
            .EnsureAsync(command.TenantId, ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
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

        var payment = Payment.Create(command.TenantId, order.Id, command.ClientId, providerOrderRef,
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

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
            connection.MarkVerified(DateTimeOffset.UtcNow);

        // #4612 — the existence check at the top of this handler is a read, and two callers for the same
        // OrderId can both pass it and both arrive here. The loser trips uq_payments_tenant_order_id, and
        // before this it escaped as a DbUpdateException the endpoint had nothing to do with: an unhandled
        // 500. It now gets the answer the sequential case gets. The stamp above rides in this same commit
        // deliberately (INV-PAY-012), which is why the try is on the SAVE and not on the add.
        if (!await _repository.TrySaveChangesAsync(payment, CancellationToken.None).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderIdExists);

        return new MonobankInvoiceResult(pageUrl, payment.Id.Value, invoiceId);
    }
}
