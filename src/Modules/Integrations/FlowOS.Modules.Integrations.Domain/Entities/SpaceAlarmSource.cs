// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;

namespace FlowOS.Modules.Integrations.Domain.Entities;

/// <summary>
/// A space's choice of where its air-alarm signal comes from (#10378, air-alarm-source-blueprint.md, owner 2026-11-14): the source's own
/// map, or by hand only. It is the ONLY per-space part of the alarm source — the region is read from the space's address, the signal is the platform's.
/// There is no row until the owner chooses; no row means <see cref="SpaceAlarmSourceMode.Map"/>.
/// </summary>
public sealed class SpaceAlarmSource : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public TenantId TenantId { get; private set; }

    public SpaceAlarmSourceMode Mode { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private SpaceAlarmSource() { }

    public static SpaceAlarmSource Choose(TenantId tenantId, SpaceAlarmSourceMode mode, string actor, DateTimeOffset now)
    {
        var source = new SpaceAlarmSource { TenantId = tenantId, Mode = mode, UpdatedAtUtc = now };
        source._events.Add(new SpaceAlarmSourceChanged(tenantId, mode, actor, now));
        return source;
    }

    /// <summary>Changes the choice. The same choice again changes nothing and raises nothing.</summary>
    public void ChangeTo(SpaceAlarmSourceMode mode, string actor, DateTimeOffset now)
    {
        if (mode == Mode)
            return;

        Mode = mode;
        UpdatedAtUtc = now;
        _events.Add(new SpaceAlarmSourceChanged(TenantId, mode, actor, now));
    }
}
