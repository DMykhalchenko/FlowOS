// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>
/// The port behind which a provider of air-alarm state sits. Exactly ONE adapter is active at a time and two never vote (owner
/// 2026-11-14): which one is a platform setting, never a per-space choice, and never a comparison of two answers.
/// </summary>
public interface IAlarmSignalSource
{
    /// <summary>The adapter's name, as it appears in the setting that chooses it and in every signal it produces.</summary>
    string Provider { get; }

    /// <summary>One read of the provider's current state. A failure is a <see cref="AlarmReadOutcome.Failed"/> result, not an exception, and never an empty snapshot.</summary>
    Task<AlarmReadResult> ReadAsync(CancellationToken cancellationToken);
}
