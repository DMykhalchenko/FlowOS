// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// How long each awaited step of ONE load took, in order, so a slow open of a surface can be traced to the read that made it slow instead of guessed at (#9384).
// A lap is the time since the previous lap (or the start): call `Lap("name")` right after the step's await. Cheap on purpose — a timestamp and a list entry — and read only for a log line.
public sealed class StepTimings
{
    private readonly TimeProvider _clock;
    private readonly long _start;
    private readonly List<(string Step, double Ms)> _steps = [];
    private long _last;

    public StepTimings(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _start = _last = _clock.GetTimestamp();
    }

    public IReadOnlyList<(string Step, double Ms)> Steps => _steps;

    public double TotalMs => _clock.GetElapsedTime(_start, _clock.GetTimestamp()).TotalMilliseconds;

    // The slowest lap, or «-» before the first one.
    public string Slowest => _steps.Count == 0 ? "-" : _steps.MaxBy(s => s.Ms).Step;

    public void Lap(string step)
    {
        var now = _clock.GetTimestamp();
        _steps.Add((step, _clock.GetElapsedTime(_last, now).TotalMilliseconds));
        _last = now;
    }

    // `roles=12 groups=40 …` — one token per step, whole milliseconds, in the order they ran.
    public string Format() => string.Join(' ', _steps.Select(s => $"{s.Step}={s.Ms:0}"));
}
