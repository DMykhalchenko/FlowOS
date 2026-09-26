using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-148 rule 2 (#6362) — a walk-in's own provider-settled payment stamps their part. Payloads come from
// SERIALIZING THE REAL events, so a rename that breaks the live drain breaks these too.
public sealed class WalkInOwnPaymentOnSettlementHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly PlatformActorId _walkIn = PlatformActorId.New();
    private readonly TrustSubjectRef _teacher = TrustSubjectRef.From(PlatformActorId.New());
    private readonly DateTimeOffset _paidAt = DateTimeOffset.UtcNow;

    private ActOccurrence OccurrenceWithWalkIn()
    {
        var occ = ActOccurrence.OpenOnSchedule(_tenant, new SlotId(_slotId), TrustSubjectRef.From(PlatformActorId.New()), DateTimeOffset.UtcNow, conductor: _teacher);
        occ.RecordStudentPresent(TrustSubjectRef.From(_walkIn), _teacher, CommitKind.WalkIn);
        return occ;
    }

    private Order OrderFor(string subjectRef)
        => Order.Create(_tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), subjectRef, 50000, "Клас", DateTimeOffset.UtcNow);

    private static Guid PartIdOf(ActOccurrence occ, PlatformActorId actor)
        => Assert.Single(occ.Parts, p => p.Subject == TrustSubjectRef.From(actor)).Id.Value;

    private (WalkInOwnPaymentOnPaymentCompletedHandler Handler, IActOccurrenceRepository Occurrences) Handler(ActOccurrence? occurrence, Order? order, Guid partId)
    {
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.FindByPartAsync(new ParticipantPartId(partId), _tenant, Arg.Any<CancellationToken>()).Returns(occurrence);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, WalkInPaymentOrderId.For(partId), Arg.Any<CancellationToken>()).Returns(order);
        return (new WalkInOwnPaymentOnPaymentCompletedHandler(occurrences, orders, NullLogger<WalkInOwnPaymentOnPaymentCompletedHandler>.Instance), occurrences);
    }

    private OutboxMessage Message(string orderRef)
        => OutboxMessage.For(_tenant, typeof(PaymentCompleted).FullName!, JsonSerializer.Serialize(new PaymentCompleted(_tenant, PaymentId.New(), orderRef, _paidAt)), DateTimeOffset.UtcNow);

    private ParticipantPart WalkInPart(ActOccurrence occ) => Assert.Single(occ.Parts, p => p.Subject == TrustSubjectRef.From(_walkIn));

    [Fact]
    public async Task ASettledWalkInOrder_StampsThePart_AndSaves()
    {
        var occ = OccurrenceWithWalkIn();
        var partId = PartIdOf(occ, _walkIn);
        var subjectRef = WalkInPaymentOrderId.For(partId);
        var (handler, occurrences) = Handler(occ, OrderFor(subjectRef), partId);

        await handler.HandleAsync(Message(subjectRef), CancellationToken.None);

        Assert.Equal(_paidAt, WalkInPart(occ).OwnPaymentSettledAt);
        await occurrences.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARetriedAttempt_StampsThePartToo()
    {
        var occ = OccurrenceWithWalkIn();
        var partId = PartIdOf(occ, _walkIn);
        var subjectRef = WalkInPaymentOrderId.For(partId);
        var (handler, _) = Handler(occ, OrderFor(subjectRef), partId);

        await handler.HandleAsync(Message(LiqPayAttemptReference.NewRetryRef(subjectRef)), CancellationToken.None);

        Assert.Equal(_paidAt, WalkInPart(occ).OwnPaymentSettledAt);
    }

    // Every consumer sees every payment: a booking's money is not this handler's, and it must not even look.
    [Fact]
    public async Task ABookingPayment_IsNotMine()
    {
        var occ = OccurrenceWithWalkIn();
        var partId = PartIdOf(occ, _walkIn);
        var (handler, occurrences) = Handler(occ, OrderFor(WalkInPaymentOrderId.For(partId)), partId);

        await handler.HandleAsync(Message(BookingPaymentOrderId.For(partId)), CancellationToken.None);

        Assert.Null(WalkInPart(occ).OwnPaymentSettledAt);
        await occurrences.DidNotReceiveWithAnyArgs().FindByPartAsync(default, default, default);
    }

    // Money landing on a voided order is owed straight back — it is not payment for the class.
    [Fact]
    public async Task AVoidedOrder_StampsNothing()
    {
        var occ = OccurrenceWithWalkIn();
        var partId = PartIdOf(occ, _walkIn);
        var subjectRef = WalkInPaymentOrderId.For(partId);
        var order = OrderFor(subjectRef);
        order.Void([], "voided by the studio", DateTimeOffset.UtcNow);
        var (handler, occurrences) = Handler(occ, order, partId);

        await handler.HandleAsync(Message(subjectRef), CancellationToken.None);

        Assert.Null(WalkInPart(occ).OwnPaymentSettledAt);
        await occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // No such part (unreachable by construction, since a part asked to pay cannot be removed): a warning, not a
    // throw — a throw would jam the row for every other subscriber of PaymentCompleted.
    [Fact]
    public async Task NoSuchPart_IsANoOp_NotAThrow()
    {
        var partId = Guid.NewGuid();
        var subjectRef = WalkInPaymentOrderId.For(partId);
        var (handler, occurrences) = Handler(null, OrderFor(subjectRef), partId);

        await handler.HandleAsync(Message(subjectRef), CancellationToken.None);

        await occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A part that is not a walk-in would make the aggregate throw; the handler must not get that far.
    [Fact]
    public async Task ABookedPart_IsANoOp_NotAThrow()
    {
        var occ = ActOccurrence.OpenOnSchedule(_tenant, new SlotId(_slotId), TrustSubjectRef.From(PlatformActorId.New()), DateTimeOffset.UtcNow, conductor: _teacher);
        occ.ExpectPart(ActRole.Student, TrustSubjectRef.From(_walkIn));
        var partId = PartIdOf(occ, _walkIn);
        var subjectRef = WalkInPaymentOrderId.For(partId);
        var (handler, occurrences) = Handler(occ, OrderFor(subjectRef), partId);

        await handler.HandleAsync(Message(subjectRef), CancellationToken.None);

        await occurrences.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
