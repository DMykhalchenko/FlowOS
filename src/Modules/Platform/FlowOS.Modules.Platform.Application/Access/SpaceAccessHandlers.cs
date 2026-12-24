// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Access;

namespace FlowOS.Modules.Platform.Application.Access;

public sealed class InviteSpaceAdministratorHandler(ISpaceAccessStore store, ISpaceOwnership ownership, TimeProvider clock)
{
    public async Task HandleAsync(InviteSpaceAdministratorCommand command, CancellationToken cancellationToken)
    {
        if (!await ownership.IsOwnerAsync(command.Inviter, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.OwnerOnly);

        var invitee = await store.FindActorByEmailAsync(command.InviteeEmail, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.PersonNotFound);

        var existing = await store.FindMemberAsync(command.Space, invitee, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            throw new InvalidOperationException(
                existing.GrantsAccess ? SpaceAccessErrors.AlreadyMember : SpaceAccessErrors.AlreadyInvited);
        }

        if (await store.HasOtherSpaceAsync(invitee, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.PersonHasOwnSpace);

        store.Add(SpaceMember.InviteAdministrator(command.Space, invitee, command.Inviter, clock.GetUtcNow()));
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class AcceptSpaceInvitationHandler(ISpaceAccessStore store, TimeProvider clock)
{
    public async Task HandleAsync(AcceptSpaceInvitationCommand command, CancellationToken cancellationToken)
    {
        var member = await store.FindMemberAsync(command.Space, command.Invitee, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.NotInvited);

        if (member.GrantsAccess)
            return;

        if (await store.HasOtherSpaceAsync(command.Invitee, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.PersonHasOwnSpace);

        member.Accept(clock.GetUtcNow());
        await store.GrantStaffAccessAsync(command.Invitee, command.Space, cancellationToken).ConfigureAwait(false);
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class RemoveSpaceAdministratorHandler(ISpaceAccessStore store, ISpaceOwnership ownership, TimeProvider clock)
{
    public async Task HandleAsync(RemoveSpaceAdministratorCommand command, CancellationToken cancellationToken)
    {
        if (!await ownership.IsOwnerAsync(command.Remover, command.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(SpaceAccessErrors.OwnerOnly);

        var member = await store.FindMemberAsync(command.Space, command.Member, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(SpaceAccessErrors.NotFound);

        member.EnsureRemovable();
        member.Withdraw(clock.GetUtcNow());
        member.WithdrawOwnershipOffer(clock.GetUtcNow());

        if (member.GrantsAccess)
            await store.RevokeStaffAccessAsync(command.Member, command.Space, cancellationToken).ConfigureAwait(false);

        store.Remove(member);
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
