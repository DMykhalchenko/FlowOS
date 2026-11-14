// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AirAlarm;

public enum AlarmReadOutcome
{
    /// <summary>The provider answered and the answer was understood.</summary>
    Snapshot = 0,

    /// <summary>The provider said nothing has changed since the last read (304).</summary>
    Unchanged = 1,

    /// <summary>No usable answer: unreachable, refused, no token, or not understood. Never means «no alarm».</summary>
    Failed = 2,
}

public sealed record AlarmReadResult(AlarmReadOutcome Outcome, AlarmSnapshot? Snapshot = null)
{
    public static AlarmReadResult Unchanged { get; } = new(AlarmReadOutcome.Unchanged);

    public static AlarmReadResult Failed { get; } = new(AlarmReadOutcome.Failed);

    public static AlarmReadResult Of(AlarmSnapshot snapshot) => new(AlarmReadOutcome.Snapshot, snapshot);
}
