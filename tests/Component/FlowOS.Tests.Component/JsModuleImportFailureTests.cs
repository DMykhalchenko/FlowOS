using Bunit;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #8103 — a JS module that cannot load (a versioned asset gone after a deploy, a network error) must cost the enhancement, never the circuit: a JSException that
// escapes OnAfterRenderAsync or an event handler ends it and reaches the prod error alert as an S2 (flowos-ops#2451). One test per module whose import was unguarded.
public sealed class JsModuleImportFailureTests : FlowOSTestContext
{
    [Fact]
    public void AFailedImportOfTheSocialLinksModule_KeepsTheEditor_WhenAKeyIsOpened()
    {
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new FailingImportJsRuntime(JSInterop.JSRuntime, "social-links"));

        var cut = Render<SocialLinks>(p => p
            .Add(c => c.Links, new Dictionary<SocialNetwork, string?>())
            .Add(c => c.NamePrefix, "studio-social")
            .Add(c => c.OnChanged, EventCallback.Factory.Create<SocialLinkChange>(this, _ => { })));

        cut.FindAll(".sl-key")[(int)SocialNetwork.Telegram].Click();

        Assert.NotEmpty(cut.FindAll("input[name='studio-social-telegram']"));
    }

    [Fact]
    public async Task AFailedImportOfTheMapModule_LeavesTheStepDrawn_WithNoPosition()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new FailingImportJsRuntime(JSInterop.JSRuntime, "address-map-picker"));

        var cut = Render<AddressMapStep>();

        Assert.Null(await cut.Instance.GetPositionAsync());
    }

    [Fact]
    public void AFailedImportOfTheConfirmStepModule_KeepsTheStep_WithItsQuestion()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new FailingImportJsRuntime(JSInterop.JSRuntime, "confirm-step"));

        var cut = Render<FlowConfirmStep>(ps => ps
            .Add(p => p.Question, "Cancel the class?")
            .Add(p => p.ConfirmLabel, "Cancel the class")
            .Add(p => p.OnConfirm, () => Task.FromResult(true))
            .Add(p => p.OnBack, EventCallback.Factory.Create(this, () => { })));

        Assert.Contains("Cancel the class?", cut.Markup);
    }

    [Fact]
    public void AFailedImportOfTheKeyRowModule_KeepsTheToggle_WithItsRow()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new FailingImportJsRuntime(JSInterop.JSRuntime, "key-row-fit"));

        var cut = Render<FlowKeyRowToggle>(ps => ps.Add(p => p.ControlsId, "keys"));

        Assert.NotNull(cut.Markup);
    }
}
