// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// #12119 — the shared context declares the interop of shell chrome once for the whole suite. A void handler declared without a
// result leaves the awaited call pending, so whichever test's render first reaches it (FlowMasterDetail's sheet attach under CI load)
// hangs until its WaitForAssertion times out. Every such call must complete at once.
public sealed class SharedJsInteropAnswersTests : FlowOSTestContext
{
    [Theory]
    [InlineData("sheet-swipe", "attach")]
    [InlineData("sheet-swipe", "detach")]
    [InlineData("sheet-swipe", "focusSearch")]
    [InlineData("sheet-focus", "attach")]
    [InlineData("sheet-focus", "detach")]
    [InlineData("flow-ring", "attach")]
    [InlineData("flow-ring", "detach")]
    [InlineData("panel-focus", "open")]
    [InlineData("panel-focus", "close")]
    public async Task ASharedVoidCall_CompletesAtOnce(string module, string identifier)
    {
        var js = JSInterop.JSRuntime;
        var handle = await js.InvokeAsync<IJSObjectReference>("import", $"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}");

        var call = handle.InvokeVoidAsync(identifier, "arg").AsTask();

        Assert.True(call.IsCompletedSuccessfully, $"{module}.{identifier} is still pending");
        await call;
    }
}
