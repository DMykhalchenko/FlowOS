// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Application.Merges;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The account of a person whose deletion request was executed is erased (DEC-303 item 2): the keys, the e-mail, the password and the
/// external logins go; the row stays disabled so the history that points at its id is kept and read as «Видалений обліковий запис».
/// </summary>
/// <remarks>
/// System-triggered by the completed request, which carries its own audit entry (the «executed» step), so there is no operator here.
/// Idempotent: the outbox delivers at least once and a redelivery finds a tombstone.
/// </remarks>
public sealed record EraseDeletedAccountCommand(PlatformActorId ActorId);

public sealed class EraseDeletedAccountHandler(
    IAccountMergeStore store, IKnownDeviceRepository knownDevices, IDeviceSessionRepository deviceSessions, TimeProvider clock)
{
    public async Task HandleAsync(EraseDeletedAccountCommand command, CancellationToken cancellationToken)
    {
        // DEC-337 item 5: the devices go with the account — first and unconditionally, so a redelivery after a half-done erasure still finishes the job.
        await knownDevices.DeleteAllForActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        // ADR-0032: the native shell's sessions and tokens go with the account the same way, so no token of a deleted account can work.
        await deviceSessions.DeleteAllForActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);

        var account = await store.FindAsync(command.ActorId.Value, cancellationToken).ConfigureAwait(false);
        if (account is null || account.IsDeleted)
            return;

        account.EraseForDeletion(clock.GetUtcNow());
        await store.DeleteExternalLoginsAsync(account.Id, cancellationToken).ConfigureAwait(false);
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
