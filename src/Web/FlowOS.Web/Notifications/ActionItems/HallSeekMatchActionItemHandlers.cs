// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X63x (4) (#12375, board ActualHallSeekMatch) — «Камерний зал · Переглянути» in the TEACHER's «Потребує дії»: a hall that fits one of their requests exists. Until now the letter, the Telegram and the push
// said so and led to /me/feed, where nothing stood. Addressed to the person, no tenant; the subject is the NOTICE (one per request, so the item is unique per request too). No deadline: it ends with the
// request. Opened only by HallSeekHallAvailable, so a redelivery can never reopen a closed one.
internal sealed class HallSeekHallAvailableActionItemHandler(CreateActionItemHandler create, TimeProvider time) : ActionItemOutboxHandler<HallSeekHallAvailable>
{
    public override string EventType => typeof(HallSeekHallAvailable).FullName!;

    protected override async Task HandleAsync(HallSeekHallAvailable domainEvent, CancellationToken cancellationToken) =>
        await create.HandleAsync(
            new CreateActionItemCommand(
                null,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.TeacherActorId.Value)),
                ActionItemType.HallSeekMatch,
                ActionItemSubjectKind.HallSeekNotice,
                domainEvent.NoticeId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
}

// The request ended without the teacher answering the row (withdrawn, expired) or by their own booking, of an offer or of the hall straight from the row: the hall is no longer one to look at. Expired — nobody's answer — for the first two;
// the booking is DONE by the person.
internal abstract class HallSeekRequestEndedMatchItemHandler<TEvent>(IHallSeekNoticeRepository notices, ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid RequestOf(TEvent domainEvent);

    protected virtual bool AsExpired => true;

    protected virtual ActionItemClosedBy By => ActionItemClosedBy.Event;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        foreach (var notice in await notices.ListForRequestAsync(HallSeekRequestId.From(RequestOf(domainEvent)), cancellationToken).ConfigureAwait(false))
            await resolve.HandleAsync(
                new ResolveActionItemsCommand(
                    ActionItemType.HallSeekMatch, ActionItemSubjectKind.HallSeekNotice, notice.Id.Value, time.GetUtcNow(), AsExpired: AsExpired, ClosedBy: By),
                cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class HallSeekRequestWithdrawnMatchItemHandler(IHallSeekNoticeRepository notices, ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekRequestEndedMatchItemHandler<HallSeekRequestWithdrawn>(notices, resolve, time)
{
    public override string EventType => typeof(HallSeekRequestWithdrawn).FullName!;

    protected override Guid RequestOf(HallSeekRequestWithdrawn domainEvent) => domainEvent.RequestId.Value;

    protected override ActionItemClosedBy By => ActionItemClosedBy.Person;
}

internal sealed class HallSeekRequestExpiredMatchItemHandler(IHallSeekNoticeRepository notices, ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekRequestEndedMatchItemHandler<HallSeekRequestExpired>(notices, resolve, time)
{
    public override string EventType => typeof(HallSeekRequestExpired).FullName!;

    protected override Guid RequestOf(HallSeekRequestExpired domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class HallSeekRequestBookedMatchItemHandler(IHallSeekNoticeRepository notices, ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekRequestEndedMatchItemHandler<HallSeekRequestBooked>(notices, resolve, time)
{
    public override string EventType => typeof(HallSeekRequestBooked).FullName!;

    protected override Guid RequestOf(HallSeekRequestBooked domainEvent) => domainEvent.RequestId.Value;

    protected override bool AsExpired => false;

    protected override ActionItemClosedBy By => ActionItemClosedBy.Person;
}
