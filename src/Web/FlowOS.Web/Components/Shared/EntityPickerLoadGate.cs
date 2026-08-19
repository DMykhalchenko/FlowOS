// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Blazor Server scopes one DbContext per circuit. When a page renders two auto-loading entity pickers
// of the same kind (e.g. the waitlist lookup + join FlowSlotPickers), their OnParametersSetAsync loads
// run concurrently on that shared context → EF Core "A second operation was started on this context
// instance" and the page falls to the error boundary (#2015). This per-circuit gate serializes picker
// loads so they execute one at a time; the reads are quick, so the cost is negligible.
public sealed class EntityPickerLoadGate : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> load)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await load().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
