namespace FlowOS.Modules.Payments.Domain.Aggregates;

public enum PaymentStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3,
    Refunded = 4,
    // Host recorded offline receipt (cash / POS / manual online).
    Accepted = 5,
    // DEC-069 — the booking this payment funded was cancelled: money is owed back, but no provider
    // refund call has been made (that is #3419's scope). A human settles it manually today.
    RefundOwed = 6,
}
