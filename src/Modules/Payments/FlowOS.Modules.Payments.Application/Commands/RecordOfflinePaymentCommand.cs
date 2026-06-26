using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// Host records that a client paid offline (cash / POS / manual online) for a booking.
// Creates the Payment and immediately marks it Accepted in one step, since the money has
// already been received at the time of recording.
public sealed record RecordOfflinePaymentCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string Method,
    string? ClientDisplayName = null);

public sealed class RecordOfflinePaymentHandler
{
    private readonly IPaymentRepository _repository;

    public RecordOfflinePaymentHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<PaymentId> HandleAsync(RecordOfflinePaymentCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .FindByOrderIdAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException("payment.order_already_recorded");

        var payment = Payment.Create(
            command.TenantId,
            command.ClientId,
            command.OrderId,
            command.AmountKopecks,
            command.Description,
            command.ClientDisplayName);

        payment.Accept(command.Method, DateTimeOffset.UtcNow);

        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return payment.Id;
    }
}
