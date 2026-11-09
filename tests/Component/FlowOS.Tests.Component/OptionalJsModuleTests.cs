using FlowOS.Web.Components;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// #2702 (prod, 2026-11-09 13:05Z) — an optional JS module (sheet-swipe, sheet-focus, …) must never take the circuit down. A module the component's own teardown had
// already released raised ObjectDisposedException out of OnAfterRenderAsync; the helper swallowed JSException, a disconnected circuit and a cancelled call, but not this.
public sealed class OptionalJsModuleTests
{
    [Fact]
    public async Task InvokeVoid_OnADisposedModule_IsSwallowed_AndReportsNothingDone()
    {
        var done = await OptionalJsModule.InvokeVoidAsync(new FakeModule(new ObjectDisposedException("Microsoft.JSInterop.Implementation.JSObjectReference")), NullLogger.Instance, "attach");

        Assert.False(done);
    }

    [Fact]
    public async Task InvokeVoid_OnAHealthyModule_ReportsDone()
    {
        var done = await OptionalJsModule.InvokeVoidAsync(new FakeModule(null), NullLogger.Instance, "attach");

        Assert.True(done);
    }

    [Fact]
    public async Task InvokeVoid_OnAnUnexpectedFault_StillThrows()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await OptionalJsModule.InvokeVoidAsync(new FakeModule(new InvalidOperationException("a real defect")), NullLogger.Instance, "attach"));
    }

    private sealed class FakeModule(Exception? throws) : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throws is { } ex ? throw ex : new ValueTask<TValue>(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
