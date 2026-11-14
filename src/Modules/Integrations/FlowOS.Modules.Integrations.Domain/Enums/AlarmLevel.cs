// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Enums;

/// <summary>
/// What a provider says about ONE region unit. Persisted by ordinal, so the numbers are written out and a new level goes at the end.
/// <para>
/// <see cref="Yellow"/> is a preliminary threat: it is shown as a quiet line and never starts an alarm (owner 2026-11-14).
/// A provider's «partial» (some districts or hromadas inside the unit, not the unit itself) is <see cref="None"/> for that unit.
/// </para>
/// </summary>
public enum AlarmLevel
{
    None = 0,
    Yellow = 1,
    Red = 2,
}
