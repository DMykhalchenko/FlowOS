// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record EraseTeacherAdsConversionsCommand(PlatformActorId ActorId);

// GDPR erasure of a person: their own Meta connection goes with its token. What was sent stays in their Meta account, which is theirs.
// A space's connection is the space's and stays. Idempotent: a redelivered message finds nothing.
public sealed class EraseTeacherAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;
    private readonly IAdClickPermissionRepository _permissions;

    public EraseTeacherAdsConversionsHandler(IAdsConversionConnectionRepository connections, IAdClickPermissionRepository permissions)
    {
        _connections = connections;
        _permissions = permissions;
    }

    public async Task HandleAsync(EraseTeacherAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        await _permissions.DeleteAllForAsync(new AdsRecipient.Teacher(command.ActorId), cancellationToken).ConfigureAwait(false);
        await _connections.RemoveForTeacherAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
