// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record EraseTeacherAdsConversionsCommand(PlatformActorId ActorId);

// GDPR erasure of a person: their own Meta connection goes with its token. What was sent stays in their Meta account, which is theirs.
// A space's connection is the space's and stays. Idempotent: a redelivered message finds nothing.
public sealed class EraseTeacherAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;

    public EraseTeacherAdsConversionsHandler(IAdsConversionConnectionRepository connections) => _connections = connections;

    public async Task HandleAsync(EraseTeacherAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        await _connections.RemoveForTeacherAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
