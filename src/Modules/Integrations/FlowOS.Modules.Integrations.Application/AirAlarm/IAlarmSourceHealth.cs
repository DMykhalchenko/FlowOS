// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>What the platform knows about whether its alarm source answers right now — shown in the space's «Джерело сигналу» (board AlarmSource / AlarmSourceDown).</summary>
/// <param name="LastReadUtc">When a read last succeeded (an answer, or «nothing changed»), or null if none has since the platform started.</param>
/// <param name="FailingSinceUtc">When the reads began to fail, or null while they succeed. A restart forgets it: a source that was never read says nothing rather than «working».</param>
public sealed record AlarmSourceStatus(DateTimeOffset? LastReadUtc, DateTimeOffset? FailingSinceUtc)
{
    public AlarmSourceState State => FailingSinceUtc is not null ? AlarmSourceState.Down : LastReadUtc is not null ? AlarmSourceState.Working : AlarmSourceState.Unknown;
}

public enum AlarmSourceState
{
    /// <summary>Never read since the platform started (or the source is switched off): not «working», and not «down» either.</summary>
    Unknown = 0,

    Working = 1,

    Down = 2,
}

public interface IAlarmSourceHealth
{
    AlarmSourceStatus Current { get; }

    void RecordSuccess(DateTimeOffset at);

    void RecordFailure(DateTimeOffset at);
}
