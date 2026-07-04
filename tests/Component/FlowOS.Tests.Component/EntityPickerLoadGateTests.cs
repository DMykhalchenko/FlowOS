using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #2015 — two auto-loading entity pickers on one page hit the shared per-circuit DbContext
// concurrently → EF "a second operation was started on this context". The gate must serialize loads
// so they never overlap.
public sealed class EntityPickerLoadGateTests
{
    [Fact]
    public async Task RunAsync_SerializesConcurrentLoads_NoOverlap()
    {
        using var gate = new EntityPickerLoadGate();
        var active = 0;
        var maxObserved = 0;

        async Task<int> Load()
        {
            var now = Interlocked.Increment(ref active);
            maxObserved = Math.Max(maxObserved, now);
            await Task.Delay(20);
            Interlocked.Decrement(ref active);
            return now;
        }

        // Fire many loads at once through the gate; if it serializes, only one runs at a time.
        var tasks = Enumerable.Range(0, 8).Select(_ => gate.RunAsync(Load)).ToArray();
        await Task.WhenAll(tasks);

        Assert.Equal(1, maxObserved);
    }

    [Fact]
    public async Task RunAsync_ReturnsEachLoadResult()
    {
        using var gate = new EntityPickerLoadGate();
        var result = await gate.RunAsync(() => Task.FromResult(42));
        Assert.Equal(42, result);
    }
}
