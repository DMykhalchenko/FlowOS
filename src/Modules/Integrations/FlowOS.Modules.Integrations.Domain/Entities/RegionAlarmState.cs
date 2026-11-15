// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;

namespace FlowOS.Modules.Integrations.Domain.Entities;

/// <summary>
/// The level a provider last reported for one region unit. Platform-global: it belongs to no studio and no person; a space reads
/// the units that contain it. A unit with no row is <see cref="AlarmLevel.None"/> — nobody has ever seen it other than quiet.
/// </summary>
public sealed class RegionAlarmState : IHasDomainEvents, IPlatformGlobal
{
    private readonly List<object> _events = [];

    public string Provider { get; private set; } = string.Empty;

    public string RegionId { get; private set; } = string.Empty;

    public AlarmLevel Level { get; private set; }

    /// <summary>When the provider says the CURRENT level began; the clock out-of-order signals are held against.</summary>
    public DateTimeOffset ObservedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Who announced the CURRENT level, as the name they bore then — set only for an alarm announced by hand (provider «manual»), where the sheet says «оголосила …»; null for a source and after a clear.</summary>
    public string? ActorName { get; private set; }

    public const int MaxActorNameLength = 128;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private RegionAlarmState() { }

    private RegionAlarmState(string provider, string regionId)
    {
        Provider = provider;
        RegionId = regionId;
    }

    /// <summary>The state of a unit that has never been seen otherwise than quiet: not stored until it first changes.</summary>
    public static RegionAlarmState Quiet(string provider, string regionId, DateTimeOffset observedAtUtc) =>
        new(provider, regionId) { Level = AlarmLevel.None, ObservedAtUtc = observedAtUtc, UpdatedAtUtc = observedAtUtc };

    /// <summary>
    /// Applies what the provider says now. Returns false — and changes nothing — when the level is the one held, or when the signal is
    /// older than what is held (apply by the observed time, never by arrival order).
    /// </summary>
    public bool Apply(AlarmLevel level, string sourceEventId, DateTimeOffset observedAtUtc, DateTimeOffset receivedAtUtc, string? actorName = null)
    {
        if (observedAtUtc < ObservedAtUtc || level == Level)
            return false;

        var previous = Level;
        Level = level;
        ObservedAtUtc = observedAtUtc;
        UpdatedAtUtc = receivedAtUtc;
        ActorName = level == AlarmLevel.None || string.IsNullOrWhiteSpace(actorName)
            ? null
            : actorName.Trim() is { Length: > MaxActorNameLength } long_ ? long_[..MaxActorNameLength] : actorName.Trim();
        _events.Add(new RegionAlarmChanged(sourceEventId, Provider, RegionId, level, previous, observedAtUtc, receivedAtUtc));
        return true;
    }
}
