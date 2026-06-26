using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

public sealed record HostPaymentView(
    Guid PaymentId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string Status,
    string? ClientDisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcceptedAt,
    string? AcceptedMethod,
    DateTimeOffset? RefundedAt,
    string? RefundReason);

public interface IHostPaymentClient
{
    Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken);
    Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken);
    Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken);
    Task RefundAsync(Guid tenantId, Guid paymentId, string reason, CancellationToken cancellationToken);
}

public sealed class HostPaymentClient : IHostPaymentClient
{
    private readonly GetPendingPaymentsForHostQueryHandler _pending;
    private readonly AcceptPaymentHandler _accept;
    private readonly RefundPaymentHandler _refund;
    private readonly RecordOfflinePaymentHandler _recordOffline;
    private readonly IPaymentRepository _repository;

    public HostPaymentClient(
        GetPendingPaymentsForHostQueryHandler pending,
        AcceptPaymentHandler accept,
        RefundPaymentHandler refund,
        RecordOfflinePaymentHandler recordOffline,
        IPaymentRepository repository)
    {
        _pending = pending;
        _accept = accept;
        _refund = refund;
        _recordOffline = recordOffline;
        _repository = repository;
    }

    public async Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var dtos = await _pending.HandleAsync(
            new GetPendingPaymentsForHostQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
        return dtos.Select(ToView).ToList();
    }

    public async Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await _repository
            .FindAsync(new PaymentId(paymentId), new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
        return payment is null ? null : ToView(PaymentDto.From(payment));
    }

    public async Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
    {
        var id = await _recordOffline.HandleAsync(
            new RecordOfflinePaymentCommand(
                new TenantId(tenantId),
                new PaymentClientId(clientId),
                orderId,
                amountKopecks,
                description,
                method,
                clientDisplayName),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
        => _accept.HandleAsync(new AcceptPaymentCommand(new TenantId(tenantId), new PaymentId(paymentId), method), cancellationToken);

    public Task RefundAsync(Guid tenantId, Guid paymentId, string reason, CancellationToken cancellationToken)
        => _refund.HandleAsync(new RefundPaymentCommand(new TenantId(tenantId), new PaymentId(paymentId), reason), cancellationToken);

    private static HostPaymentView ToView(PaymentDto dto) => new(
        dto.Id, dto.OrderId, dto.AmountKopecks, dto.Description, dto.Status,
        dto.ClientDisplayName, dto.CreatedAt, dto.AcceptedAt, dto.AcceptedMethod,
        dto.RefundedAt, dto.RefundReason);
}
