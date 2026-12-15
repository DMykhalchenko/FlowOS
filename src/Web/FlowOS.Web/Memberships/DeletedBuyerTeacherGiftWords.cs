// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Memberships;

// #12603 (DEC-431) — the teacher gift's twin of DeletedBuyerGiftWordsConsumer: when a gift settles, a buyer who deleted their account takes the recipient's name and the wish with them. The events carry no buyer for
// every case, so the gift is read; a live buyer's gift keeps its words.
public abstract class DeletedBuyerTeacherGiftWordsConsumer(ITeacherMembershipRepository teacher, IActorAddressResolver accounts, EraseSettledTeacherGiftWordsHandler erase) : IOutboxEventHandler
{
    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var gift = await teacher.FindGiftOfTeacherAsync(payload.GiftId, payload.TeacherId, cancellationToken).ConfigureAwait(false);
        if (gift is null || await accounts.FindLiveAccountAsync(gift.Buyer, cancellationToken).ConfigureAwait(false) is not null)
            return;

        await erase.HandleAsync(new EraseSettledTeacherGiftWordsCommand(payload.TeacherId, payload.GiftId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(PlatformActorId TeacherId, TeacherMembershipGiftId GiftId);
}

public sealed class DeletedBuyerWordsOnTeacherGiftActivated(ITeacherMembershipRepository teacher, IActorAddressResolver accounts, EraseSettledTeacherGiftWordsHandler erase)
    : DeletedBuyerTeacherGiftWordsConsumer(teacher, accounts, erase)
{
    public override string EventType => typeof(TeacherMembershipGiftActivated).FullName!;
}

public sealed class DeletedBuyerWordsOnTeacherGiftExpired(ITeacherMembershipRepository teacher, IActorAddressResolver accounts, EraseSettledTeacherGiftWordsHandler erase)
    : DeletedBuyerTeacherGiftWordsConsumer(teacher, accounts, erase)
{
    public override string EventType => typeof(TeacherMembershipGiftExpired).FullName!;
}

public sealed class DeletedBuyerWordsOnTeacherGiftRefunded(ITeacherMembershipRepository teacher, IActorAddressResolver accounts, EraseSettledTeacherGiftWordsHandler erase)
    : DeletedBuyerTeacherGiftWordsConsumer(teacher, accounts, erase)
{
    public override string EventType => typeof(TeacherMembershipGiftRefunded).FullName!;
}

// An order that ended with no gift (cancelled by the teacher, or seven days passed).
public sealed class DeletedBuyerWordsOnTeacherGiftOrderClosed(IActorAddressResolver accounts, EraseClosedTeacherGiftOrderWordsHandler erase) : IOutboxEventHandler
{
    public string EventType => typeof(TeacherGiftOrderClosed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        if (await accounts.FindLiveAccountAsync(payload.Buyer, cancellationToken).ConfigureAwait(false) is not null)
            return;

        await erase.HandleAsync(new EraseClosedTeacherGiftOrderWordsCommand(payload.Buyer, payload.OrderId), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(PlatformActorId Buyer, TeacherGiftOrderId OrderId);
}
