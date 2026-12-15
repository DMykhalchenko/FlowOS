// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// D45-V1 (#8110, D52-X97): a field that already shows an error is re-checked while the person types — after a pause of <see cref="Delay"/> with no keystroke, so a fast typist is
/// not round-tripped per key and the message goes away as soon as the value is right. Every other field stays on the commit (change) event; this is only ever scheduled for a field
/// with an error on it. A newer keystroke replaces the one waiting.
/// </summary>
internal sealed class LiveRevalidation : IDisposable
{
    internal static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    private CancellationTokenSource? _pending;

    public void Schedule(string? value, Func<string?, Task> commit)
    {
        _pending?.Cancel();
        _pending?.Dispose();
        var source = _pending = new CancellationTokenSource();
        _ = RunAsync(value, commit, source.Token);
    }

    private static async Task RunAsync(string? value, Func<string?, Task> commit, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Delay, cancellationToken).ConfigureAwait(false);
            await commit(value).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
    }
}
