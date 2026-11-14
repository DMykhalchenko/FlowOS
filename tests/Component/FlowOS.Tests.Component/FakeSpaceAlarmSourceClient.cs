// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// The client behind the block «Тривога» of the integrations settings: what the sheet shows, and what the person chose.
internal sealed class FakeSpaceAlarmSourceClient : ISpaceAlarmSourceClient
{
    public SpaceAlarmSourceView? View { get; set; }

    public bool ThrowOnSet { get; set; }

    // A refusal of the domain: an InvalidOperationException whose message is a registered dot-namespaced key.
    public string? RefuseWith { get; set; }

    public List<SpaceAlarmSourceMode> Chosen { get; } = [];

    public Task<SpaceAlarmSourceView?> GetAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(View);

    public Task SetModeAsync(TenantId tenantId, SpaceAlarmSourceMode mode, string actor, CancellationToken cancellationToken)
    {
        if (RefuseWith is not null)
            throw new InvalidOperationException(RefuseWith);

        if (ThrowOnSet)
            throw new InvalidOperationException("save failed");

        Chosen.Add(mode);
        View = View is null ? null : View with { Mode = mode };
        return Task.CompletedTask;
    }
}
