using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #10178: a FlowSheet opened from INSIDE another sheet's content - the crop sheet of FlowUpload inside the gallery sheet. The host re-ran every sheet's content on each of its renders,
// which handed the nested FlowSheet new parameters, which upserted its entry and asked the host to render again: an endless loop, with the circuit too busy to answer the crop
// panel's OnOpened, so the crop never opened and the person saw «Завантажую фото…» and then a generic failure. The host now draws an entry again only when the entry was replaced.
public sealed class FlowSheetHostNestedSheetTests : FlowOSTestContext
{
    // The outer sheet's content: a component that takes a fragment (a parameter Blazor cannot prove unchanged, as FlowUpload's TriggerContent is) and owns a state of its own.
    private sealed class Inner : ComponentBase
    {
        private bool _open;

        [Parameter] public RenderFragment? Trigger { get; set; }

        public void Open()
        {
            _open = true;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.AddContent(0, Trigger);

            if (!_open)
                return;

            builder.OpenComponent<FlowSheet>(1);
            builder.AddAttribute(2, nameof(FlowSheet.OnClose), EventCallback.Factory.Create(this, () => { }));
            builder.AddAttribute(3, nameof(FlowSheet.ChildContent), (RenderFragment)(c => c.AddContent(0, "the nested sheet")));
            builder.CloseComponent();
        }
    }

    private sealed class Outer : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<FlowSheet>(0);
            builder.AddAttribute(1, nameof(FlowSheet.OnClose), EventCallback.Factory.Create(this, () => { }));
            builder.AddAttribute(2, nameof(FlowSheet.ChildContent), (RenderFragment)(c =>
            {
                c.OpenComponent<Inner>(0);
                c.AddAttribute(1, nameof(Inner.Trigger), (RenderFragment)(t => t.AddContent(0, "the outer sheet")));
                c.CloseComponent();
            }));
            builder.CloseComponent();
        }
    }

    [Fact]
    public async Task ASheetOpenedFromInsideAnotherSheet_IsDrawn_AndTheHostSettles()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        // Without the fix the loop never lets a render finish, and a hang is not a failure anyone can read: the third hundred notifications end it with a message.
        var notifications = 0;
        Services.GetRequiredService<SheetHostState>().Changed += () =>
        {
            if (++notifications == 300)
                throw new InvalidOperationException("the sheet host was asked to render 300 times: a nested sheet and the host are re-rendering each other without end (#10178)");
        };
        var host = Render<FlowSheetHost>();
        Render<Outer>();
        host.WaitForAssertion(() => Assert.Contains("the outer sheet", host.Markup));

        // The positive half first: only the outer sheet is up, so an absence below means something.
        Assert.DoesNotContain("the nested sheet", host.Markup);

        await host.InvokeAsync(() => FindInner(host).Open());

        host.WaitForAssertion(() => Assert.Contains("the nested sheet", host.Markup));

        var rendersWhenSettled = host.RenderCount;
        await Task.Delay(400);

        Assert.Equal(rendersWhenSettled, host.RenderCount);
        Assert.InRange(notifications, 1, 20);
    }

    // #13892: with no host mounted (the app's shell) the phone's «back» asks for the sheet on top — the nested one first, then the one under it, then none.
    [Fact]
    public async Task WithNoHost_TheSheetOnTopIsTheOneToClose()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var sheets = Services.GetRequiredService<SheetHostState>();
        var told = 0;
        sheets.InPlaceChanged += () => told++;
        Assert.Null(sheets.CloseInPlace);

        var cut = Render<Stacked>();
        await cut.InvokeAsync(() => sheets.CloseInPlace!());

        Assert.Equal("nested", cut.Instance.Closed);

        cut.Render(p => p.Add(c => c.Nested, false));
        await cut.InvokeAsync(() => sheets.CloseInPlace!());

        Assert.Equal("outer", cut.Instance.Closed);

        cut.Render(p => p.Add(c => c.Shown, false));

        Assert.Null(sheets.CloseInPlace);
        Assert.Equal(4, told);
    }

    private sealed class Stacked : ComponentBase
    {
        [Parameter] public bool Shown { get; set; } = true;

        [Parameter] public bool Nested { get; set; } = true;

        public string? Closed { get; private set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Shown)
            {
                builder.OpenComponent<FlowSheet>(0);
                builder.AddAttribute(1, nameof(FlowSheet.OnClose), EventCallback.Factory.Create(this, () => { Closed = "outer"; }));
                builder.CloseComponent();
            }

            if (Shown && Nested)
            {
                builder.OpenComponent<FlowSheet>(2);
                builder.AddAttribute(3, nameof(FlowSheet.OnClose), EventCallback.Factory.Create(this, () => { Closed = "nested"; }));
                builder.CloseComponent();
            }
        }
    }

    private static Inner FindInner(IRenderedComponent<FlowSheetHost> host) => host.FindComponent<Inner>().Instance;
}
