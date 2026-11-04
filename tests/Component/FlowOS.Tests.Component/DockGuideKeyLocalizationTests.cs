using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3011 — the contextual dock's help key was the literal "Guide", both as FlowDock's fallback
// (`?? "Guide"`) and at each call site, while its neighbours Закрити/Зберегти were localized. It sits on
// the onboarding gate — the first screen a new account sees — where the help panel is collapsed by
// default, so for a Ukrainian-speaking newcomer the only way into the help was an English word.
//
// These assert under the UKRAINIAN culture on purpose. Under `en` a literal and a correct lookup render
// the same three characters, so an en-only test passes on the broken code and proves nothing — the same
// trap as asserting a resource key exists while a literal sits beside it.
//
// The fallback is covered separately from the panel heading because they failed independently: the
// fallback is what a surface gets for FORGETTING to pass a label, which is how the next surface will
// meet it (#3008 was the same shape — a default nobody passed explicitly was what everyone saw).
public sealed class DockGuideKeyLocalizationTests : FlowOSTestContext
{
    private const string GuideUk = "Довідка";

    public DockGuideKeyLocalizationTests()
        => Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomy());

    [Theory]
    [InlineData("uk", GuideUk)]
    [InlineData("en", "Guide")]
    public void TheDockGuideKey_FallsBackToTheLocalizedWord_WhenNoLabelIsPassed(string culture, string expected)
    {
        InCulture(culture, () =>
        {
            var dock = Services.GetRequiredService<ShellDockState>();
            var rendered = Render<FlowDock>();

            dock.Enter(new DockContext(
                OnSave: Microsoft.AspNetCore.Components.EventCallback.Empty,
                SaveLabel: "Зберегти",
                OnClose: () => { },
                CloseLabel: "Закрити",
                CloseEnabled: true,
                OnGuide: () => { }));
            rendered.Render();

            Assert.Contains(expected, rendered.Markup, StringComparison.Ordinal);
        });
    }

    // The first-run disciplines gate's guide panel. It lived on the standalone DisciplineGate component until the
    // gate moved inside the unified settings tree (#6951); the teacher's own category body draws it now (a student has no gate, #6959).
    [Fact]
    public void TheGateGuidePanelHeading_IsLocalized()
    {
        InCulture("uk", () =>
        {
            Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>());
            var rendered = Render<TeacherDisciplinesSettingsBody>(parameters => parameters
                .Add(p => p.GateActive, true));

            var heading = rendered.Find(".guide .gl").TextContent;
            Assert.Contains(GuideUk, heading, StringComparison.Ordinal);
        });
    }

    private static void InCulture(string culture, Action body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private sealed class StubTaxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "water";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [new("Hatha", "water")];
    }
}
