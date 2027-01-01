// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>Takes back what an earlier «Дозволити» of the same browser kept for this recipient: after a refusal nothing is sent (DEC-456, rule 3).</summary>
public sealed class RefuseAdClickHandler(IAdClickPermissionRepository permissions)
{
    public async Task HandleAsync(RefuseAdClickCommand command, CancellationToken cancellationToken)
    {
        if (await permissions.FindAsync(command.Recipient, command.VisitorKey, cancellationToken).ConfigureAwait(false) is not { } kept)
            return;

        permissions.Remove(kept);
        await permissions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
