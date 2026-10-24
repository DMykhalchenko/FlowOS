using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8390 — the «Умови» sheet over the phone front door (board SpaceCond). Each negative carries its control in the same
// test: an "absent" claim must fail for a sheet that simply rendered nothing.
public sealed class StudioConditionsSheetTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private static StudioPublicHome Home(StudioPublicConditions conditions, string? street = "вул. Сагайдачного, 12", string? locality = "Поділ") =>
        new("Demo Studio", Slug, street, locality, null, null, [], [], [], Conditions: conditions);

    private static StudioPublicConditions Some() => new(
    [
        new StudioPublicConditionGroup("safety", "Світло й безпека",
        [
            new StudioPublicConditionItem("power.generator", "Генератор", IsOwn: false, Hours: 6),
            new StudioPublicConditionItem("safety.shelter", "Укриття", IsOwn: false, ShelterWhere: "підвал", ShelterMinutes: 2),
        ], []),
        new StudioPublicConditionGroup("access", "Доступність",
            [new StudioPublicConditionItem("access.step_free", "Без сходинок", IsOwn: false)],
            ["Ліфт", "Доступний туалет"]),
        new StudioPublicConditionGroup("own", "",
            [new StudioPublicConditionItem("Кіт Барсик", "Кіт Барсик", IsOwn: true)], []),
    ]);

    private IRenderedComponent<StudioConditionsSheet> Render(StudioPublicHome home) =>
        Render<StudioConditionsSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug));

    [Fact]
    public void Groups_AreTheCataloguesOwn_EachWithItsRows_AndTheDetailOnTheRight()
    {
        var cut = Render(Home(Some()));

        Assert.Equal(["Світло й безпека", "Доступність"], cut.FindAll(".scs-group").Take(2).Select(g => g.TextContent));
        var generator = cut.FindAll(".scs-row")[0];
        Assert.Equal("Генератор", generator.QuerySelector(".scs-name")!.TextContent);
        Assert.Contains("6", generator.QuerySelector(".scs-detail")!.TextContent);
        var shelter = cut.FindAll(".scs-row")[1];
        Assert.Contains("2", shelter.QuerySelector(".scs-detail")!.TextContent);
        Assert.Equal("підвал", shelter.QuerySelector(".scs-where")!.TextContent.Trim());
    }

    [Fact]
    public void ARowWithNoDetail_DrawsNoDetailCell()
    {
        var cut = Render(Home(Some()));

        var stepFree = cut.FindAll(".scs-row").Single(r => r.QuerySelector(".scs-name")!.TextContent == "Без сходинок");
        Assert.Null(stepFree.QuerySelector(".scs-detail"));
        Assert.NotNull(cut.FindAll(".scs-row")[0].QuerySelector(".scs-detail"));
    }

    [Fact]
    public void Accessibility_NamesWhatIsMissing_AndOnlyThere()
    {
        var cut = Render(Home(Some()));

        var missing = Assert.Single(cut.FindAll(".scs-missing"));
        Assert.Contains("Ліфт", missing.TextContent);
        Assert.Contains("Доступний туалет", missing.TextContent);
    }

    [Fact]
    public void AnOwnAmenity_IsMarkedOwn_AndASystemOneIsNot()
    {
        var withOwnInGroup = new StudioPublicConditions(
        [
            new StudioPublicConditionGroup("props", "Реквізит",
            [
                new StudioPublicConditionItem("props.mats", "Килимки", IsOwn: false),
                new StudioPublicConditionItem("Пледи", "Пледи", IsOwn: true),
            ], []),
        ]);

        var cut = Render(Home(withOwnInGroup));

        var rows = cut.FindAll(".scs-row");
        Assert.Null(rows[0].QuerySelector(".scs-own"));
        Assert.NotNull(rows[1].QuerySelector(".scs-own"));
    }

    [Fact]
    public void Address_IsTheFirstBlock_WithItsLocality_AndOnlyWhenTheStudioHasOne()
    {
        var with = Render(Home(Some()));
        Assert.Equal("вул. Сагайдачного, 12", with.Find(".scs-street").TextContent);
        Assert.Equal("Поділ", with.Find(".scs-locality").TextContent);

        var without = Render(Home(Some(), street: null));
        Assert.Empty(without.FindAll(".scs-address"));
    }

    [Fact]
    public void Frame_IsTheHigherSheet_TitledByTheSection_AndClosesBackToThePage()
    {
        var cut = Render(Home(Some()));

        Assert.Contains("shs--tall", cut.Find(".shs").ClassList);
        Assert.Equal($"/s/{Slug}", cut.Find("a.shs-scrim").GetAttribute("href"));
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".shs-title").TextContent));
    }
}
