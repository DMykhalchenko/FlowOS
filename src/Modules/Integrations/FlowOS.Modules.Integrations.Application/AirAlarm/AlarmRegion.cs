// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>The units of the provider's map a space is read against: its alarm counts for the space when ANY of them is red (blueprint answer 2).</summary>
/// <param name="Name">How the region is written to the owner: «м. Київ», «Львівська область».</param>
/// <param name="ShortName">The name the row «Джерело сигналу» opens with: «Київ», «Львівська область» — a city without its «м. ».</param>
/// <param name="Uids">The provider's UIDs, as the region strings of the source index them.</param>
public sealed record AlarmRegion(string Name, string ShortName, IReadOnlyList<string> Uids);
