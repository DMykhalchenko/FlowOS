// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X63l (#12147, board ActualSeekRequest) — a request for a session addressed to a teacher stands in their «Потребує дії» until they answer it, the student withdraws it or it expires.
// The recipient is the person, there is no tenant and no deadline: expiry is the request's own (a renewal would outrun a fixed one). An open request («Усім викладачам») has no addressee
// and opens nothing. Dark behind Release.Relationships.Seek; closing is not gated, so a flag turned off leaves no row stuck.
internal sealed class SessionRequestActionItemHandler(CreateActionItemHandler create, IReleaseFlagGate releases, TimeProvider time)
    : ActionItemOutboxHandler<SessionInterestRequested>
{
    public override string EventType => typeof(SessionInterestRequested).FullName!;

    protected override async Task HandleAsync(SessionInterestRequested domainEvent, CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.RelationshipsSeek))
            return;

        // A request to a teacher is the teacher's own; one that names a studio and no teacher belongs to the studio (#12493), shown to its people on read like any space item.
        ActionItemRecipient recipient;
        TenantId? tenant = null;
        if (domainEvent.PractitionerId is { } practitioner)
            recipient = ActionItemRecipient.From(RecipientRef.ForActor(practitioner.Value));
        else if (domainEvent.StudioHintId is { } studio)
        {
            tenant = new TenantId(studio);
            recipient = ActionItemRecipient.ForSpace(tenant.Value);
        }
        else
            return;

        await create.HandleAsync(
            new CreateActionItemCommand(
                tenant,
                recipient,
                ActionItemType.SessionRequest,
                ActionItemSubjectKind.SessionInterestRequest,
                domainEvent.RequestId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The teacher's answer closes the row as done; a withdrawn or expired request closes it as one nobody answered.
internal abstract class SessionRequestClosedActionItemHandler<TEvent>(ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid RequestOf(TEvent domainEvent);

    protected virtual bool AsExpired => false;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken) =>
        await resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.SessionRequest, ActionItemSubjectKind.SessionInterestRequest, RequestOf(domainEvent), time.GetUtcNow(), AsExpired: AsExpired),
            cancellationToken).ConfigureAwait(false);
}

internal sealed class SessionRequestAcknowledgedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SessionRequestClosedActionItemHandler<SessionInterestAcknowledged>(resolve, time)
{
    public override string EventType => typeof(SessionInterestAcknowledged).FullName!;

    protected override Guid RequestOf(SessionInterestAcknowledged domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class SessionRequestDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SessionRequestClosedActionItemHandler<SessionInterestDeclined>(resolve, time)
{
    public override string EventType => typeof(SessionInterestDeclined).FullName!;

    protected override Guid RequestOf(SessionInterestDeclined domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class SessionRequestWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SessionRequestClosedActionItemHandler<SessionInterestWithdrawn>(resolve, time)
{
    public override string EventType => typeof(SessionInterestWithdrawn).FullName!;

    protected override bool AsExpired => true;

    protected override Guid RequestOf(SessionInterestWithdrawn domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class SessionRequestExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SessionRequestClosedActionItemHandler<SessionInterestExpired>(resolve, time)
{
    public override string EventType => typeof(SessionInterestExpired).FullName!;

    protected override bool AsExpired => true;

    protected override Guid RequestOf(SessionInterestExpired domainEvent) => domainEvent.RequestId.Value;
}

// A «Шукаю» request ends with a booking on a class it was told about (D52-X63q): answered, so the row is done.
internal sealed class SessionRequestBookedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SessionRequestClosedActionItemHandler<SessionInterestBooked>(resolve, time)
{
    public override string EventType => typeof(SessionInterestBooked).FullName!;

    protected override Guid RequestOf(SessionInterestBooked domainEvent) => domainEvent.RequestId.Value;
}
