// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S3/K11 (#7427) — a host asked a teacher to take over a class: «Марія просить замінити» appears in HER «Потребує дії» with the response deadline. The
// recipient is the teacher (a person, not the space — she answers for herself); the subject is the request. The same event closes «Потрібна заміна» for the class: the host
// has asked another, which is what that item asked of them. Made only while the request is still Pending, so a redelivered opening never reopens an answered one.
internal sealed class SubstitutionRequestedActionItemHandler : ActionItemOutboxHandler<SubstitutionRequested>
{
    public override string EventType => typeof(SubstitutionRequested).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly ResolveActionItemsHandler _resolve;
    private readonly ISubstitutionRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public SubstitutionRequestedActionItemHandler(
        CreateActionItemHandler create, ResolveActionItemsHandler resolve, ISubstitutionRequestRepository requests, IScheduleSlotRepository slots, TimeProvider time)
    {
        _create = create;
        _resolve = resolve;
        _requests = requests;
        _slots = slots;
        _time = time;
    }

    protected override async Task HandleAsync(SubstitutionRequested domainEvent, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(domainEvent.TenantId, domainEvent.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is not { Status: SubstitutionStatus.Pending })
            return;

        var now = _time.GetUtcNow();
        var slot = await _slots.FindAsync(domainEvent.SlotId, domainEvent.TenantId, cancellationToken).ConfigureAwait(false);

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.RequestedActorId.Value)),
                ActionItemType.SubstitutionRequest,
                ActionItemSubjectKind.SubstitutionRequest,
                domainEvent.RequestId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: domainEvent.ResponseDeadlineUtc,
                ClassStartsAtUtc: slot?.TimeRange?.StartUtc,
                Now: now),
            cancellationToken).ConfigureAwait(false);

        await LeaderNeededActionItems.CloseAsync(_resolve, domainEvent.SlotId, now, cancellationToken).ConfigureAwait(false);
    }
}
