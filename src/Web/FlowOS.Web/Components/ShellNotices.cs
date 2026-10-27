// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The two live notices of the shell (D41-L1, D41-F6a/F6b, #7752): a polite announcement for what happened without a
// screen to show it («Заняття скасовано»), and ONE toast with an action («Скасувати») that gives the state back.
// Scoped per circuit, like ShellDockState. FlowNotices draws both once for the whole shell.
public sealed class ShellNotices : IDisposable
{
    // D41-L1: a toast that carries an action lives up to ten seconds. The cap is not configurable per call — a longer
    // life is a decision of the canon, not of a page.
    public static readonly TimeSpan MaxToastLifetime = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private ITimer? _timer;
    private DateTimeOffset _dueAt;
    private TimeSpan _remaining;
    private bool _paused;

    public ShellNotices(TimeProvider time) => _time = time;

    public string? Announcement { get; private set; }

    // Changes on every announcement, so the same sentence said twice is read twice: a live region reads a CHANGE.
    public int AnnouncementVersion { get; private set; }

    public ShellToast? Toast { get; private set; }

    public event Action? Changed;

    public void Announce(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        lock (_gate)
        {
            Announcement = text;
            AnnouncementVersion++;
        }
        Changed?.Invoke();
    }

    // A toast that only says something happened — no action (D52-C8: a created item with nothing to open).
    public void ShowToast(string text, TimeSpan? lifetime = null) => Show(text, null, null, lifetime);

    // One at a time: a new toast replaces the one on screen.
    public void ShowToast(string text, string actionLabel, Func<Task> undo, TimeSpan? lifetime = null)
        => Show(text, actionLabel, undo, lifetime);

    private void Show(string text, string? actionLabel, Func<Task>? undo, TimeSpan? lifetime)
    {
        var life = lifetime is { } l && l > TimeSpan.Zero && l < MaxToastLifetime ? l : MaxToastLifetime;
        lock (_gate)
        {
            StopTimer();
            var toast = new ShellToast(text, actionLabel, undo);
            Toast = toast;
            _paused = false;
            _remaining = life;
            StartTimer(toast);
        }
        Changed?.Invoke();
    }

    // Hover or focus on the toast holds the clock: a keyboard user cannot reach a ten-second control in time.
    public void PauseToast()
    {
        lock (_gate)
        {
            if (Toast is null || _paused)
                return;
            _paused = true;
            _remaining = _dueAt - _time.GetUtcNow();
            if (_remaining < TimeSpan.Zero)
                _remaining = TimeSpan.Zero;
            StopTimer();
        }
    }

    public void ResumeToast()
    {
        lock (_gate)
        {
            if (Toast is null || !_paused)
                return;
            _paused = false;
            StartTimer(Toast);
        }
    }

    public void DismissToast(ShellToast? toast = null)
    {
        lock (_gate)
        {
            if (Toast is null || (toast is not null && !ReferenceEquals(toast, Toast)))
                return;
            StopTimer();
            Toast = null;
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (_gate)
            StopTimer();
    }

    private void StartTimer(ShellToast toast)
    {
        _dueAt = _time.GetUtcNow() + _remaining;
        _timer = _time.CreateTimer(_ => DismissToast(toast), null, _remaining, Timeout.InfiniteTimeSpan);
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }
}

public sealed record ShellToast(string Text, string? ActionLabel, Func<Task>? Undo);
