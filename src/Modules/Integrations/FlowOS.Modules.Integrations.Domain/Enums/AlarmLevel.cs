// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Enums;

/// <summary>
/// What a provider says about ONE region unit. Persisted by ordinal, so the numbers are written out and a new level goes at the end.
/// <para>
/// <see cref="Yellow"/> is a preliminary threat: it is shown as a quiet line and never starts an alarm (owner 2026-11-14).
/// <see cref="Partial"/> is the provider's «partial»: some districts or hromadas INSIDE the unit are in alarm, not the unit itself (owner 2026-11-14: it too is a yellow quiet line, never <c>Alarm</c>).
/// </para>
/// </summary>
public enum AlarmLevel
{
    None = 0,
    Yellow = 1,
    Red = 2,

    /// <summary>Something inside the unit is in alarm, the unit itself is not. Appended after Red: the levels are persisted by ordinal.</summary>
    Partial = 3,
}
