using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Attendance;

namespace FlowOS.Tests.Component;

// #6362 PR 4b — for tests that render EventDetail without exercising the walk-in payment step: an unpriced class,
// nothing owed. Explicit rather than an NSubstitute default, which would answer these sealed-record results with null.
internal sealed class NullWalkInPaymentClient : IWalkInPaymentClient
{
    public Task<WalkInPaymentState> RequestAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult(new WalkInPaymentState(WalkInPaymentKind.Free));

    public Task<WalkInCheckout> OpenCheckoutAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
        => Task.FromResult(new WalkInCheckout(null, null, "payment.order_not_found"));

    public Task<WalkInPaymentState> RecordCashAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, CancellationToken cancellationToken)
        => Task.FromResult(WalkInPaymentState.Refused("payment.order_not_found"));

    // #6424
    public Task<WalkInTerminalCharge> StartTerminalChargeAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
        => Task.FromResult(new WalkInTerminalCharge(null, null, "payment.order_not_found"));

    public Task<string?> GetTerminalChargeStatusAsync(Guid slotId, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);

    public Task<WalkInRosterPayments> GetRosterAsync(Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken)
        => Task.FromResult(WalkInRosterPayments.None);

    public Task<long?> GetOutstandingAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<long?>(null);
}
