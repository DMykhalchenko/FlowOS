// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// «Додайте адресу заняття» (INV-SCH-020, #8950): the owner gave the class its place, so the item closes. Closing a closed item, or one that was never
// opened, changes nothing — at-least-once delivery may replay this.
internal sealed class ClassPlaceOnPlaceSetActionItemHandler : ActionItemOutboxHandler<ClassPlaceSet>
{
    public override string EventType => typeof(ClassPlaceSet).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public ClassPlaceOnPlaceSetActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ClassPlaceSet domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.ClassPlace, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
