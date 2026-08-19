// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Practitioner;

// Scoped per Blazor circuit: caches whether the practitioner discipline gate is active.
// Gate fires when Status == Draft AND no disciplines set.
internal sealed class PractitionerGateState
{
    private bool? _gateActive;

    public async ValueTask<bool> IsGateActiveAsync(
        PlatformActorId actorId, IPractitionerClient client, CancellationToken cancellationToken)
    {
        if (_gateActive.HasValue) return _gateActive.Value;
        var profile = await client.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        _gateActive = profile is { Status: "Draft" } && profile.Disciplines.Count == 0;
        return _gateActive.Value;
    }

    public void MarkCleared() => _gateActive = false;
}
