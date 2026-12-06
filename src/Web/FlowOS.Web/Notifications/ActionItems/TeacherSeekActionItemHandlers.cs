// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X63c (#12156 layer 4, board SpaceSeekTeacherSheet) — a space's request for a teacher stands in the «Потребує дії» of every teacher it reaches until they answer, the space withdraws it or it expires.
// The rows are CREATED by TeacherSeekSweep (a profile that gains the discipline later is reached too), so only the closing is an event: the teacher's answer closes THEIR row as done, a withdrawn or expired
// request closes every row as one nobody answered. Closing is not gated by the release flag, so a flag turned off leaves no row stuck.
internal sealed class TeacherSeekRespondedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TeacherSeekResponded>
{
    public override string EventType => typeof(TeacherSeekResponded).FullName!;

    protected override async Task HandleAsync(TeacherSeekResponded domainEvent, CancellationToken cancellationToken) =>
        await resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, domainEvent.RequestId.Value, time.GetUtcNow(),
                RecipientRef: ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.TeacherId.Value)).Value, ClosedBy: ActionItemClosedBy.Person),
            cancellationToken).ConfigureAwait(false);
}

internal abstract class TeacherSeekClosedActionItemHandler<TEvent>(ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid RequestOf(TEvent domainEvent);

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken) =>
        await resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, RequestOf(domainEvent), time.GetUtcNow(), AsExpired: true),
            cancellationToken).ConfigureAwait(false);
}

internal sealed class TeacherSeekWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : TeacherSeekClosedActionItemHandler<TeacherSeekRequestWithdrawn>(resolve, time)
{
    public override string EventType => typeof(TeacherSeekRequestWithdrawn).FullName!;

    protected override Guid RequestOf(TeacherSeekRequestWithdrawn domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class TeacherSeekExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : TeacherSeekClosedActionItemHandler<TeacherSeekRequestExpired>(resolve, time)
{
    public override string EventType => typeof(TeacherSeekRequestExpired).FullName!;

    protected override Guid RequestOf(TeacherSeekRequestExpired domainEvent) => domainEvent.RequestId.Value;
}
