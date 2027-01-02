// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// Whether the app says «Немає інтернету» (#14129, D29-C2). A drop shorter than the delay says nothing; an app started with no network says it at once, since there is no screen yet to keep.
public sealed class ShellConnection : IDisposable
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1.5);

    // The phone names a network before every address answers, so what failed is read a moment later and once more.
    public static readonly TimeSpan[] ReadAgainAfter = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)];

    private readonly object _gate = new();
    private readonly IShellNetwork _network;
    private readonly ITimer _timer;
    private bool _gone;
    private int _reads = ReadAgainAfter.Length;

    public ShellConnection(IShellNetwork network, TimeProvider clock)
    {
        _network = network;
        _timer = clock.CreateTimer(_ => Due(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _gone = network.IsGone;
        IsLost = _gone;
        _network.Changed += Check;
    }

    public bool IsLost { get; private set; }

    /// <summary>The network is back and what failed is still being read again.</summary>
    public bool IsReturning => !_gone && _reads < ReadAgainAfter.Length;

    public event Action? Changed;

    /// <summary>What failed for want of a network can be read now.</summary>
    public event Action? Returned;

    /// <summary>Asks the phone again: an app that slept may have missed the change.</summary>
    public void Check()
    {
        var changed = false;
        lock (_gate)
        {
            var gone = _network.IsGone;
            if (gone == _gone)
                return;

            _gone = gone;
            if (gone)
            {
                Wait(Delay);
            }
            else if (IsLost || _reads < ReadAgainAfter.Length)
            {
                // A short drop right after a return: what failed before it is still to be read, so the reading starts over.
                IsLost = false;
                _reads = 0;
                Wait(ReadAgainAfter[0]);
                changed = true;
            }
            else
            {
                Wait(Timeout.InfiniteTimeSpan);
            }
        }

        if (changed)
            Changed?.Invoke();
    }

    public void Dispose()
    {
        _network.Changed -= Check;
        _timer.Dispose();
    }

    private void Due()
    {
        var returned = false;
        lock (_gate)
        {
            if (_gone)
            {
                if (IsLost)
                    return;

                IsLost = true;
            }
            else if (_reads < ReadAgainAfter.Length)
            {
                _reads++;
                if (_reads < ReadAgainAfter.Length)
                    Wait(ReadAgainAfter[_reads]);
                returned = true;
            }
            else
            {
                return;
            }
        }

        if (returned)
            Returned?.Invoke();
        Changed?.Invoke();
    }

    private void Wait(TimeSpan time) => _timer.Change(time, Timeout.InfiniteTimeSpan);
}
