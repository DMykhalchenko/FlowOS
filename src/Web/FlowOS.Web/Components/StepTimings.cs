// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;

namespace FlowOS.Web.Components;

// How long each awaited step of ONE load took, in order, so a slow open of a surface can be traced to the read that made it slow instead of guessed at (#9384).
// A lap is the time since the previous lap (or the start): call `Lap("name")` right after the step's await. Cheap on purpose — a timestamp and a list entry — and read only for a log line.
//
// With an ActivitySource it is also a trace: a root span for the load and one child span per step, so the spans other instrumentation starts meanwhile (Npgsql: every SQL command) nest
// under the step that ran them. A step's name is only known when it ends, so its span is opened as «step» after the previous one and renamed by the lap. Dispose ends whatever is open,
// so a load that returns early or throws leaves no span running. Nothing is allocated for tracing when no listener is registered (StartActivity returns null).
public sealed class StepTimings : IDisposable
{
    private readonly TimeProvider _clock;
    private readonly ActivitySource? _source;
    private readonly long _start;
    private readonly List<(string Step, double Ms)> _steps = [];
    private readonly Activity? _root;
    private Activity? _step;
    private long _last;

    public StepTimings(TimeProvider? clock = null, ActivitySource? source = null, string? name = null)
    {
        _clock = clock ?? TimeProvider.System;
        _source = source;
        _start = _last = _clock.GetTimestamp();
        _root = _source?.StartActivity(name ?? "load");
        _step = _source?.StartActivity("step");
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

        if (_step is not null)
        {
            _step.DisplayName = step;
            _step.Stop();
        }

        _step = _source?.StartActivity("step");
    }

    // `roles=12 groups=40 …` — one token per step, whole milliseconds, in the order they ran.
    public string Format() => string.Join(' ', _steps.Select(s => $"{s.Step}={s.Ms:0}"));

    public void Dispose()
    {
        // The step opened after the last lap is the tail (the work after the final await): no name, no span worth showing.
        _step?.Dispose();
        _root?.Dispose();
    }
}
