using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

public sealed class Payment : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PaymentId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string OrderId { get; private set; } = string.Empty;
    public PaymentClientId ClientId { get; private set; }
    public long AmountKopecks { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public PaymentStatus Status { get; private set; }
    public string? CallbackData { get; private set; }
    public string? FailureCode { get; private set; }
    public string? ClientDisplayName { get; private set; }
    public MonobankInvoiceId? MonobankInvoiceId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public string? AcceptedMethod { get; private set; }
    public DateTimeOffset? RefundedAt { get; private set; }
    public string? RefundReason { get; private set; }
    public DateTimeOffset? RefundOwedAt { get; private set; }

    // #2872 — the PrivatBank «Термінал» (NFC POS) operation token, recorded when the in-person charge is
    // handed to the terminal app and kept so the check.php/reverse.php calls can correlate the operation
    // across the app-to-app round-trip. Null for every non-POS payment.
    public PosOperationToken? PosOperationToken { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private Payment() { }

    private Payment(PaymentId id, TenantId tenantId, string orderId, PaymentClientId clientId,
        long amountKopecks, string description, string? clientDisplayName, DateTimeOffset createdAt)
    {
        Id = id; TenantId = tenantId; OrderId = orderId; ClientId = clientId;
        AmountKopecks = amountKopecks; Description = description;
        ClientDisplayName = clientDisplayName;
        Status = PaymentStatus.Pending; CreatedAt = createdAt;
    }

    public static Payment Create(TenantId tenantId, PaymentClientId clientId, string orderId,
        long amountKopecks, string description, string? clientDisplayName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        if (amountKopecks <= 0)
            throw new InvalidOperationException("payment.amount_invalid");

        var now = DateTimeOffset.UtcNow;
        var payment = new Payment(PaymentId.New(), tenantId, orderId, clientId, amountKopecks, description, clientDisplayName, now);
        payment._events.Add(new PaymentCreated(tenantId, payment.Id, orderId, clientId, amountKopecks, description, now));
        return payment;
    }

    public void Accept(string method, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(method);

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Accepted;
        AcceptedAt = now;
        AcceptedMethod = method;
        _events.Add(new PaymentAccepted(TenantId, Id, OrderId, method, now));
    }

    public void MarkCompleted(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CallbackData = callbackData;
        CompletedAt = now;
        _events.Add(new PaymentCompleted(TenantId, Id, OrderId, now));
    }

    public void MarkFailed(string failureCode, string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        CallbackData = callbackData;
        FailedAt = now;
        _events.Add(new PaymentFailed(TenantId, Id, OrderId, failureCode, now));
    }

    public void AttachMonobankInvoice(MonobankInvoiceId invoiceId, string pageUrl, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        MonobankInvoiceId = invoiceId;
        _events.Add(new MonobankInvoiceCreated(TenantId, Id, OrderId, invoiceId, pageUrl, now));
    }

    public void MarkCompletedByMonobank(string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackData);

        if (Status != PaymentStatus.Pending)
            return; // idempotent — same invoiceId, already processed

        if (MonobankInvoiceId is null)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Completed;
        CallbackData = callbackData;
        CompletedAt = now;
        _events.Add(new MonobankPaymentCompleted(TenantId, Id, OrderId, MonobankInvoiceId.Value, now));
    }

    public void MarkFailedByMonobank(string failureCode, string callbackData, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (Status != PaymentStatus.Pending)
            return; // idempotent

        if (MonobankInvoiceId is null)
            throw new InvalidOperationException("payment.invalid_transition");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        CallbackData = callbackData;
        FailedAt = now;
        _events.Add(new MonobankPaymentFailed(TenantId, Id, OrderId, MonobankInvoiceId.Value, failureCode, now));
    }

    // #2872 — the in-person PrivatBank «Термінал» (NFC POS) charge is realtime and BANK-CONFIRMED, so it
    // models like the online (Monobank) flow and NOT the manual Accept: Create (Pending) → record the
    // operation token as the terminal handoff starts → MarkPosChargeCompleted/Failed on the check.php
    // result. The order must NOT be fulfilled before completion — a token in flight is not money received.
    public void InitiatePosCharge(PosOperationToken token, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException("payment.invalid_transition");

        if (PosOperationToken is not null)
            throw new InvalidOperationException("payment.pos_charge_already_initiated");

        PosOperationToken = token;
        _events.Add(new PosChargeInitiated(TenantId, Id, OrderId, now));
    }

    public void MarkPosChargeCompleted(string bankReference, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bankReference);

        // Idempotent: check.php can be polled more than once, and a terminal state is sticky — a late
        // result never flips an already-settled charge.
        if (Status != PaymentStatus.Pending)
            return;

        if (PosOperationToken is null)
            throw new InvalidOperationException("payment.pos_charge_not_initiated");

        Status = PaymentStatus.Completed;
        CallbackData = bankReference;
        CompletedAt = now;
        _events.Add(new PosChargeCompleted(TenantId, Id, OrderId, now));
    }

    public void MarkPosChargeFailed(string failureCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);

        if (Status != PaymentStatus.Pending)
            return; // idempotent, same as completion

        if (PosOperationToken is null)
            throw new InvalidOperationException("payment.pos_charge_not_initiated");

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
        FailedAt = now;
        _events.Add(new PosChargeFailed(TenantId, Id, OrderId, failureCode, now));
    }

    public void MarkRefunded(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.refund_requires_completed");

        Status = PaymentStatus.Refunded;
        RefundReason = reason;
        RefundedAt = now;
        _events.Add(new PaymentRefunded(TenantId, Id, OrderId, reason, now));
    }

    // DEC-069 — cancelling the booking this payment funded records the obligation; it makes no
    // provider-side call (#3419's scope). Idempotent: at-least-once outbox delivery must be able to
    // see the same cancellation twice without erroring on the second one.
    public void MarkRefundOwed(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status is PaymentStatus.RefundOwed)
            return;

        if (Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            throw new InvalidOperationException("payment.refund_owed_requires_completed");

        Status = PaymentStatus.RefundOwed;
        RefundReason = reason;
        RefundOwedAt = now;
        _events.Add(new PaymentRefundOwed(TenantId, Id, OrderId, reason, now));
    }
}
