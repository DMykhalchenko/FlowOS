using Bunit;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #3008 — the gate's drum named «Роль і студії», a settings category retired in #2890/#2891 when facet
// activation moved into the header account menu. It is the first screen a new account sees, so the very
// first thing the app told a newcomer about itself was a room it does not have.
//
// The assertion is on the RENDERED labels, not on the parameter keys. A key guard would have passed
// throughout the defect — `Disciplines.SectionRole` was a perfectly valid key that resolved to a perfectly
// good string; the string just named nothing. It would also pass if a key were swapped for one that
// resolves to empty, which renders a blank slot and looks like a styling bug.
//
// Both siblings are asserted, because the drum says WHERE YOU STAND: the left one was «Вигляд», a real
// category that is simply not adjacent to Disciplines, and the issue only ever reported the right one.
public sealed class DisciplineGateDrumSiblingsTests : FlowOSTestContext
{
    // bUnit seals its service provider on the first resolve, and these tests resolve the localizer before
    // rendering — so registration cannot live in the render helper.
    public DisciplineGateDrumSiblingsTests()
        => Services.AddSingleton<IDisciplineTaxonomyReader>(new StubTaxonomy());

    [Fact]
    public void TheDrum_NamesTheCategoriesThatActuallyNeighbourDisciplines()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var drum = RenderDrumText();

        Assert.Contains(localizer["Disciplines.SectionSecurity"].Value, drum, StringComparison.Ordinal);
        Assert.Contains(localizer["Settings.Section.PaymentMethods"].Value, drum, StringComparison.Ordinal);
        Assert.Contains(localizer["Disciplines.SectionDisciplines"].Value, drum, StringComparison.Ordinal);
    }

    // The retired category, named outright. The test above would still pass if «Роль і студії» were
    // rendered as a fourth item beside the right ones.
    [Fact]
    public void TheDrum_NoLongerNamesTheRetiredRoleAndStudiosCategory()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<PublicResource>>();
        var drum = RenderDrumText();

        Assert.DoesNotContain(localizer["Disciplines.SectionRole"].Value, drum, StringComparison.Ordinal);
    }

    private string RenderDrumText()
    {
        var rendered = Render<DisciplineGate>(parameters => parameters
            .Add(p => p.Entries, [new DisciplineTaxonomyEntry("Hatha", "water")])
            .Add(p => p.Selected, new HashSet<string>())
            .Add(p => p.OnSave, () => Task.CompletedTask));

        return rendered.Find(".ftrack").TextContent;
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
