// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Domain.Events;

/// <summary>
/// A region unit changed state at the provider — a PLATFORM fact, not tenant-scoped (air-alarm-source-blueprint.md → Event contract).
/// <see cref="IsActive"/> is true only for <see cref="AlarmLevel.Red"/>: a yellow or partial level is carried in <see cref="Level"/> for the
/// quiet line and never means an alarm.
/// </summary>
/// <param name="SourceEventId">A deterministic hash of (provider, region, level, observed time); the dedupe key of the inbox.</param>
/// <param name="Provider">Which adapter produced it.</param>
/// <param name="RegionId">The provider's identifier of the unit (for alerts.in.ua, the decimal UID).</param>
/// <param name="Level">The new level.</param>
/// <param name="PreviousLevel">The level it replaced, so a consumer need not read the state to know what changed.</param>
/// <param name="ObservedAtUtc">When the provider says it changed (its own clock where it has one).</param>
/// <param name="ReceivedAtUtc">When FlowOS saw it.</param>
public sealed record RegionAlarmChanged(
    string SourceEventId,
    string Provider,
    string RegionId,
    AlarmLevel Level,
    AlarmLevel PreviousLevel,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset ReceivedAtUtc)
{
    public bool IsActive => Level == AlarmLevel.Red;
}
