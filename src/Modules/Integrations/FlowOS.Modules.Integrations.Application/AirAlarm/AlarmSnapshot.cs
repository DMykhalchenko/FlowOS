// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>What one provider said about every region unit it covers, at one moment.</summary>
/// <param name="Provider">The adapter's name.</param>
/// <param name="ObservedAtUtc">The provider's own clock where it has one, otherwise when FlowOS read it.</param>
/// <param name="Levels">The level of each unit by the provider's region id. A unit the provider has no entry for is absent, which is «unknown», never «quiet».</param>
/// <param name="ActorName">Who announced it, for a hand-announced alarm only.</param>
public sealed record AlarmSnapshot(string Provider, DateTimeOffset ObservedAtUtc, IReadOnlyDictionary<string, AlarmLevel> Levels, string? ActorName = null);
