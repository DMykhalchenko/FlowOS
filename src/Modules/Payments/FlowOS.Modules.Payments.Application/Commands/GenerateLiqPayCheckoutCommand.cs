using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record GenerateLiqPayCheckoutCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string CallbackUrl,
    string ReturnUrl);

public sealed record LiqPayCheckoutResult(string Data, string Signature, Guid PaymentId);

public sealed class GenerateLiqPayCheckoutHandler
{
    private readonly IPaymentRepository _repository;
    private readonly ILiqPaySignatureService _signature;

    public GenerateLiqPayCheckoutHandler(IPaymentRepository repository, ILiqPaySignatureService signature)
    {
        _repository = repository;
        _signature = signature;
    }

    public async Task<LiqPayCheckoutResult> HandleAsync(GenerateLiqPayCheckoutCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindByOrderIdAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("payment.order_id_exists");

        var payment = Payment.Create(command.TenantId, command.ClientId, command.OrderId, command.AmountKopecks, command.Description);
        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Amount in LiqPay is in major currency units (hryvnias), 2 decimal places.
        var amountHryvnias = Money.FromKopecks(command.AmountKopecks).Uah;

        var payload = new
        {
            version = 3,
            public_key = "{{liqpay_public_key}}",
            action = "pay",
            amount = amountHryvnias.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            currency = "UAH",
            description = command.Description,
            order_id = command.OrderId,
            server_url = command.CallbackUrl,
            result_url = command.ReturnUrl
        };

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data);

        return new LiqPayCheckoutResult(data, sig, payment.Id.Value);
    }
}
