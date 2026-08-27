// SPDX-License-Identifier: Apache-2.0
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
    string? WalletId = null);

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
        var existing = await _repository.FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderIdExists);

        var order = await _orders
            // #4544 — an order that already exists keeps the payee it was created with (the event's owner,
            // for a booking). Studio(...) is only the fallback for an order this call is the first to
            // provision, which on this rail is a tenant-admin charge and is the venue's by definition.
            .EnsureAsync(command.TenantId, ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken)
            .ConfigureAwait(false);

        var payment = Payment.Create(command.TenantId, order.Id, command.ClientId, command.OrderId,
            command.AmountKopecks, command.Description, provider: PaymentProvider.Monobank);
        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #4544 — the order's payee (DEC-094 rule 1), which is the event's owner and not the venue it
        // happens in.
        var credential = await _credentialResolver.ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        var (invoiceId, pageUrl) = await _api.CreateInvoiceAsync(
            command.AmountKopecks, command.Description, command.OrderId,
            command.WebHookUrl, command.RedirectUrl, credential.PlaintextCredential,
            command.SaveCard, command.WalletId, cancellationToken).ConfigureAwait(false);

        payment.AttachMonobankInvoice(new MonobankInvoiceId(invoiceId), pageUrl, DateTimeOffset.UtcNow);

        // monobank accepted the tenant's own token, which is what earns LastVerifiedAt (#3388). No row
        // means the credential came from the platform-wide dev fallback (ADR-0009), which belongs to no
        // tenant connection — nothing to stamp.
        var connection = await _connections
            // #4544 — the same party whose token monobank just accepted, so the stamp lands on the rail
            // that took the money.
            .FindAsync(order.Payee, PaymentProvider.Monobank, cancellationToken)
            .ConfigureAwait(false);

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
            connection.MarkVerified(DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MonobankInvoiceResult(pageUrl, payment.Id.Value, invoiceId);
    }
}
