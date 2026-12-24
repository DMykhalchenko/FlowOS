// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Access;

namespace FlowOS.Modules.Platform.Application.Access;

public sealed class OfferSpaceOwnershipHandler(ISpaceAccessStore store, ISpaceOwnership ownership, TimeProvider clock)
{
    public async Task HandleAsync(OfferSpaceOwnershipCommand command, CancellationToken cancellationToken)
    {
        if (!await ownership.IsOwnerAsync(command.Owner, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.OwnerOnly);

        var members = await store.ListMembersAsync(command.Space, cancellationToken).ConfigureAwait(false);
        if (members.Any(m => m.OwnershipOfferedAtUtc is not null && m.ActorId != command.Candidate))
            throw new InvalidOperationException(SpaceAccessErrors.OwnershipAlreadyOffered);

        var candidate = await store.FindMemberAsync(command.Space, command.Candidate, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.NotFound);

        candidate.OfferOwnership(command.Owner, clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class WithdrawSpaceOwnershipOfferHandler(ISpaceAccessStore store, ISpaceOwnership ownership, TimeProvider clock)
{
    public async Task HandleAsync(WithdrawSpaceOwnershipOfferCommand command, CancellationToken cancellationToken)
    {
        if (!await ownership.IsOwnerAsync(command.Owner, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.OwnerOnly);

        var members = await store.ListMembersAsync(command.Space, cancellationToken).ConfigureAwait(false);
        if (members.FirstOrDefault(m => m.OwnershipOfferedAtUtc is not null) is not { } offered)
            return;

        var candidate = await store.FindMemberAsync(command.Space, offered.ActorId, cancellationToken).ConfigureAwait(false);
        candidate?.WithdrawOwnershipOffer(clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class AcceptSpaceOwnershipHandler(ISpaceAccessStore store, ISpaceOwnership ownership, TimeProvider clock)
{
    public async Task HandleAsync(AcceptSpaceOwnershipCommand command, CancellationToken cancellationToken)
    {
        var candidate = await store.FindMemberAsync(command.Space, command.Candidate, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.OwnershipNotOffered);

        if (candidate.Role == SpaceRole.Owner)
            return;

        // An offer lives only as long as the one who made it still owns the space.
        if (candidate.OwnershipOfferedBy is not { } offeredBy
            || !await ownership.IsOwnerAsync(offeredBy, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.OwnershipNotOffered);

        var now = clock.GetUtcNow();
        var former = await store.FindMemberAsync(command.Space, offeredBy, cancellationToken).ConfigureAwait(false);
        if (former is null)
            store.Add(SpaceMember.FormerOwner(command.Space, offeredBy, now));

        // A space has one owner and the database holds it to that, so the former owner's row is stepped down first, in the same transaction.
        await store.InTransactionAsync(async () =>
        {
            former?.StepDownToAdministrator();
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            candidate.TakeOwnership(offeredBy, now);
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class DeclineSpaceOwnershipHandler(ISpaceAccessStore store, TimeProvider clock)
{
    public async Task HandleAsync(DeclineSpaceOwnershipCommand command, CancellationToken cancellationToken)
    {
        var candidate = await store.FindMemberAsync(command.Space, command.Candidate, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.OwnershipNotOffered);

        candidate.DeclineOwnership(clock.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
