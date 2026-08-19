// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Admin;

// Scoped per Blazor circuit: caches whether the admin discipline gate is active.
// Gate is active when PlaceCharacteristics.DisciplinesWelcomed.Count == 0.
internal sealed class AdminDisciplineGateState
{
    private bool? _gateActive;

    public async ValueTask<bool> IsGateActiveAsync(
        TenantId tenantId, IStudioSettingsClient client, CancellationToken cancellationToken)
    {
        if (_gateActive.HasValue) return _gateActive.Value;
        var disciplines = await client.GetDisciplinesWelcomedAsync(tenantId, cancellationToken).ConfigureAwait(false);
        _gateActive = disciplines.Count == 0;
        return _gateActive.Value;
    }

    public void MarkCleared() => _gateActive = false;
}
