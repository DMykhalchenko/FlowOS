using Bunit;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #10076 — a full page load renders the gallery editor statically first, then throws that instance away.
// OnAfterRenderAsync never runs for it, so nothing was attached; its DisposeAsync still asked JS to detach and
// the runtime answered "JavaScript interop calls cannot be issued at this time", logged as an unhandled
// exception on every load. The fix is to detach only what was attached.
public sealed class GalleryTileGridDisposeTests : FlowOSTestContext
{
    public GalleryTileGridDisposeTests()
    {
        JSInterop.SetupVoid("flowosGalleryReorder.attach", _ => true).SetVoidResult();
        JSInterop.SetupVoid("flowosGalleryReorder.detach", _ => true).SetVoidResult();
    }

    // The positive half: without it "no detach" would also pass for a component that never detaches anything.
    [Fact]
    public async Task ARenderedGrid_DetachesWhatItAttached()
    {
        var cut = Render<GalleryTileGrid>(p => p.Add(c => c.Refs, ["a", "b"]));

        await cut.Instance.DisposeAsync();

        JSInterop.VerifyInvoke("flowosGalleryReorder.attach", 1);
        JSInterop.VerifyInvoke("flowosGalleryReorder.detach", 1);
    }

    // A component that was only prerendered has had no OnAfterRenderAsync and no injected services at all, which
    // is exactly what an instance that never rendered looks like; it must dispose without touching JS.
    [Fact]
    public async Task AGridThatWasNeverRendered_DisposesWithoutCallingJs()
    {
        await new GalleryTileGrid().DisposeAsync();

        JSInterop.VerifyNotInvoke("flowosGalleryReorder.detach");
    }
}
