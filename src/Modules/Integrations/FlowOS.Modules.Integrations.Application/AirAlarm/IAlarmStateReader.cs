// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>
/// What the platform holds about alarms RIGHT NOW, for the consumer that puts classes into an alarm and takes them out.
/// </summary>
/// <param name="RedRegions">The provider's region ids that read red (<c>R</c>).</param>
/// <param name="YellowRegions">The provider's region ids that read yellow (<c>Y</c>) or partial (<c>P</c>, something inside them): a quiet line, never an alarm.</param>
/// <param name="RedSince">When each red region turned red (the state's own observation time): the age of an alarm, and whether the host's end came before it.</param>
/// <param name="ManualSince">When each hand-announced alarm began.</param>
/// <param name="HostEnded">When the host of each space ended its alarm («Завершити тривогу»).</param>
/// <param name="ManualRedSpaces">The spaces whose owner or administrator announced an alarm by hand and has not ended it: a manual alarm is ended only by a manual all-clear (owner 2026-11-14).</param>
public sealed record ActiveAlarmState(
    IReadOnlySet<string> RedRegions,
    IReadOnlySet<string> YellowRegions,
    IReadOnlySet<Guid> ManualRedSpaces,
    IReadOnlyDictionary<string, DateTimeOffset>? RedSince = null,
    IReadOnlyDictionary<Guid, DateTimeOffset>? ManualSince = null,
    IReadOnlyDictionary<Guid, DateTimeOffset>? HostEnded = null)
{
    public static ActiveAlarmState None { get; } = new(new HashSet<string>(), new HashSet<string>(), new HashSet<Guid>());

    public IReadOnlyDictionary<string, DateTimeOffset> RedSinceOrEmpty => RedSince ?? new Dictionary<string, DateTimeOffset>();

    public IReadOnlyDictionary<Guid, DateTimeOffset> ManualSinceOrEmpty => ManualSince ?? new Dictionary<Guid, DateTimeOffset>();

    public IReadOnlyDictionary<Guid, DateTimeOffset> HostEndedOrEmpty => HostEnded ?? new Dictionary<Guid, DateTimeOffset>();
}

public interface IAlarmStateReader
{
    Task<ActiveAlarmState> ReadAsync(string provider, CancellationToken cancellationToken);

    /// <summary>The alarm announced by hand for this space, or null when none is in force.</summary>
    Task<ManualAlarmView?> ReadManualAsync(TenantId tenantId, CancellationToken cancellationToken);
}
