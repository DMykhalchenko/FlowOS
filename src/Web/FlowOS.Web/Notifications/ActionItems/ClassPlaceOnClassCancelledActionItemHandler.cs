// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// A cancelled class needs no place: the «додайте адресу заняття» item closes with it.
internal sealed class ClassPlaceOnClassCancelledActionItemHandler : ActionItemOutboxHandler<ClassCancelled>
{
    public override string EventType => typeof(ClassCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public ClassPlaceOnClassCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ClassCancelled domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.ClassPlace, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
