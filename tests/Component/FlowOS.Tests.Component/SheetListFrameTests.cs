using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K6f (#9923) — the head of a list in a sheet is painted with the host's own gradient in the host's coordinates; the browser reports the host's height (js/slf-face.js) and the head's CSS sizes its copy of the
// gradient with it. The component's part is to hand its head to the module when it appears and to let it go when it is disposed — the circuit must not keep an observer on a box that is gone.
public sealed class SheetListFrameTests : FlowOSTestContext
{
    [Fact]
    public async Task TheHeadIsHandedToTheModule_WhenItAppears_AndReleasedWhenTheFrameIsDisposed()
    {
        var module = JSInterop.SetupModule($"./js/slf-face.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("attach", _ => true).SetVoidResult();
        module.SetupVoid("detach", _ => true).SetVoidResult();

        var cut = Render<SheetListFrame>(p => p
            .Add(c => c.Head, (RenderFragment)(b => b.AddContent(0, "Запросити викладача")))
            .AddChildContent("rows"));

        Assert.Single(cut.FindAll(".slf-head"));
        module.VerifyInvoke("attach");

        await cut.Instance.DisposeAsync();

        module.VerifyInvoke("detach");
    }

    [Fact]
    public async Task WithoutTheModule_TheFrameStillRenders_AndDisposesQuietly()
    {
        JSInterop.SetupModule($"./js/slf-face.js?v={FlowOS.Web.AssetVersion.Current}")
            .Mode = JSRuntimeMode.Loose;

        var cut = Render<SheetListFrame>(p => p.Add(c => c.Head, (RenderFragment)(b => b.AddContent(0, "head"))));

        Assert.Single(cut.FindAll(".slf-list"));
        await cut.Instance.DisposeAsync();
    }
}
