namespace FlowOS.Modules.Payments.Domain.Aggregates;

public enum PaymentStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3,
    Refunded = 4
}
