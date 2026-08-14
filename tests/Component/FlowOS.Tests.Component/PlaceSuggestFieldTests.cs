using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3886 — PlaceSuggestField is the locality-only extraction of StudioSettingsBody's street-address
// suggestion mechanism (#3519/#3529/#3537). These tests mirror StudioSettingsPageTests' address-suggestion
// coverage, narrowed to what this component actually promises: typed text always commits, a resolved
// suggestion applies ONLY the locality (never a street or coordinates — this component tracks neither),
// and the fallback chain (Locality → Street → the suggestion's own Main) never leaves the field blank.
public sealed class PlaceSuggestFieldTests : FlowOSTestContext
{
    [Fact]
    public void TypedText_CommitsThroughValueChanged_WithNoProviderConfigured()
    {
        string? committed = null;
        var cut = Render<PlaceSuggestField>(parameters => parameters
            .Add(p => p.Label, "City")
            .Add(p => p.Name, "city")
            .Add(p => p.Value, "")
            .Add(p => p.ValueChanged, v => committed = v));

        cut.Find("input[name=city]").Change("Kyiv");

        Assert.Equal("Kyiv", committed);
    }

    [Fact]
    public void NoSuggestionsRendered_WhenProviderUnrecognised()
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:SuggestionProvider"] = "bogus" })
            .Build());

        var cut = Render<PlaceSuggestField>(parameters => parameters
            .Add(p => p.Label, "City")
            .Add(p => p.Name, "city")
            .Add(p => p.Value, ""));

        Assert.NotEmpty(cut.FindAll("input[name=city]"));
        Assert.DoesNotContain("psf-opt", cut.Markup);
    }

    [Fact]
    public async Task SelectingASuggestion_AppliesOnlyTheLocality()
    {
        string? committed = null;
        var cut = RenderWithPhoton(v => committed = v,
            new PlaceSuggestField.ResolvedPlace("вул. Тестова, 1", "Київ", 50.45, 30.52));

        await cut.InvokeAsync(() => cut.Instance.OnSuggestions([
            new PlaceSuggestField.PlaceSuggestion("place-1", "вул. Тестова, 1", "Київ, Україна")
        ]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psf-opt")));
        cut.Find(".psf-opt").Click();

        cut.WaitForAssertion(() =>
        {
            // The street half of the resolved place is never applied — this field has no street slot.
            Assert.Equal("Київ", committed);
            Assert.Empty(cut.FindAll(".psf-opt"));
        });
    }

    [Fact]
    public async Task SelectingASuggestion_FallsBackToStreet_WhenTheResolvedPlaceHasNoLocality()
    {
        string? committed = null;
        var cut = RenderWithPhoton(v => committed = v,
            new PlaceSuggestField.ResolvedPlace("Named Venue", null, null, null));

        await cut.InvokeAsync(() => cut.Instance.OnSuggestions([
            new PlaceSuggestField.PlaceSuggestion("place-1", "Named Venue", "")
        ]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psf-opt")));
        cut.Find(".psf-opt").Click();

        cut.WaitForAssertion(() => Assert.Equal("Named Venue", committed));
    }

    [Fact]
    public async Task SelectingASuggestion_FallsBackToTheSuggestionsOwnMain_WhenResolveReturnsNull()
    {
        string? committed = null;
        var cut = RenderWithPhoton(v => committed = v, resolved: null);

        await cut.InvokeAsync(() => cut.Instance.OnSuggestions([
            new PlaceSuggestField.PlaceSuggestion("place-1", "Kyiv", "")
        ]));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psf-opt")));
        cut.Find(".psf-opt").Click();

        cut.WaitForAssertion(() => Assert.Equal("Kyiv", committed));
    }

    [Fact]
    public async Task DefaultProvider_CreditsOpenStreetMap_NotGoogle()
    {
        var cut = RenderWithPhoton(_ => { },
            new PlaceSuggestField.ResolvedPlace("Street", "City", 1, 2));

        await cut.InvokeAsync(() => cut.Instance.OnSuggestions([
            new PlaceSuggestField.PlaceSuggestion("place-1", "Street", "City")
        ]));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("OpenStreetMap", cut.Markup);
            Assert.DoesNotContain("Powered by Google", cut.Markup);
        });
    }

    private IRenderedComponent<PlaceSuggestField> RenderWithPhoton(
        Action<string> onValueChanged, PlaceSuggestField.ResolvedPlace? resolved)
    {
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Geo:SuggestionProvider"] = "photon" })
            .Build());

        // Loose mode covers the module's fire-and-forget calls (start / setInputValue / dispose); the one
        // call whose RESULT drives behaviour is planned explicitly — same pattern as
        // StudioSettingsPageTests.RenderWithMapsKey, which this component's mechanism was extracted from.
        JSInterop.Mode = JSRuntimeMode.Loose;
        var module = JSInterop.SetupModule("./js/geo-suggest.js");
        // resolve() lives on the per-instance HANDLE start() returns (#3886). No explicit "start" setup
        // needed: bUnit's Loose mode auto-answers an unconfigured InvokeAsync<IJSObjectReference> with a
        // working loose-mode reference (not null), and its own invocations route through this module's
        // registered Setups below.
        module.Setup<PlaceSuggestField.ResolvedPlace?>("resolve", _ => true).SetResult(resolved);

        return Render<PlaceSuggestField>(parameters => parameters
            .Add(p => p.Label, "City")
            .Add(p => p.Name, "city")
            .Add(p => p.Value, "")
            .Add(p => p.ValueChanged, onValueChanged));
    }
}
