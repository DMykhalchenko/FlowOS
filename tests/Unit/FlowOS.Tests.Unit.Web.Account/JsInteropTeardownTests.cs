// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// flowos-ops#2035/#2059 — a navigate-away cancels a JS-interop call already in flight during
// DisposeAsync, and that surfaces as TaskCanceledException, not JSDisconnectedException. Both mean
// the circuit is already gone; neither may reach CircuitHost as an unhandled exception.
public sealed class JsInteropTeardownTests
{
    [Fact]
    public async Task DisposeQuietlyAsync_SwallowsTaskCanceledException()
    {
        await JsInteropTeardown.DisposeQuietlyAsync(() => throw new TaskCanceledException());
    }

    [Fact]
    public async Task DisposeQuietlyAsync_SwallowsOperationCanceledException()
    {
        await JsInteropTeardown.DisposeQuietlyAsync(() => throw new OperationCanceledException());
    }

    [Fact]
    public async Task DisposeQuietlyAsync_SwallowsJSDisconnectedException()
    {
        await JsInteropTeardown.DisposeQuietlyAsync(() => throw new JSDisconnectedException("gone"));
    }

    [Fact]
    public async Task DisposeQuietlyAsync_DoesNotSwallowOtherExceptions()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            JsInteropTeardown.DisposeQuietlyAsync(() => throw new InvalidOperationException()).AsTask());
    }
}
