// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>Deletes what this browser left for the recipient, the events that still wait included: after it nothing is sent (DEC-456, rule 3).</summary>
public sealed class RefuseAdClickHandler(IAdClickPermissionRepository permissions, IPendingAdsConversionRepository pending)
{
    public async Task HandleAsync(RefuseAdClickCommand command, CancellationToken cancellationToken)
    {
        await pending.DeleteForVisitorAsync(command.Recipient, command.VisitorKey, cancellationToken).ConfigureAwait(false);

        if (await permissions.FindAsync(command.Recipient, command.VisitorKey, cancellationToken).ConfigureAwait(false) is not { } kept)
            return;

        permissions.Remove(kept);
        await permissions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
