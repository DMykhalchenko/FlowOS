// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public sealed record GetTeacherAdsConversionsQuery(PlatformActorId ActorId);

public sealed class GetTeacherAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;

    public GetTeacherAdsConversionsHandler(IAdsConversionConnectionRepository connections) => _connections = connections;

    public async Task<AdsConversionsView> HandleAsync(GetTeacherAdsConversionsQuery query, CancellationToken cancellationToken) =>
        AdsConversionsView.Of(await _connections.FindForTeacherAsync(query.ActorId, cancellationToken).ConfigureAwait(false));
}
