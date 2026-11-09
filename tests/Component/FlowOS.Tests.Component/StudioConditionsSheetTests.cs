using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8390 — the «Умови» sheet over the phone front door (board SpaceCond, D19-R5): three groups, a group with nothing declared
// is not drawn. Each negative carries its control in the same test: an "absent" claim must fail for a sheet that simply
// rendered nothing.
public sealed class StudioConditionsSheetTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private static StudioPublicHome Home(
        StudioPublicConditions? conditions, StudioPublicNearby[]? nearby = null,
        string? street = "вул. Сагайдачного, 12", string? locality = "Поділ", string? note = null) =>
        new("Demo Studio", Slug, street, locality, null, null, [], [], [], Conditions: conditions, Nearby: nearby, AddressNote: note);

    private static StudioPublicConditionItem Shelter(
        int? minutes = 2, string? outcome = "PauseAndShelter", int? transfer = 45, string? where = "підвал", string? note = null) =>
        new("safety.shelter", "Укриття", IsOwn: false, ShelterWhere: where, ShelterMinutes: minutes,
            ShelterOutcome: outcome, ShelterTransferAfterMinutes: transfer, ShelterNote: note);

    private static StudioPublicConditions Some(StudioPublicConditionItem? shelter = null) => new(
    [
        new StudioPublicConditionGroup("safety", "Світло й безпека",
        [
            new StudioPublicConditionItem("power.generator", "Генератор", IsOwn: false, Hours: 8),
            shelter ?? Shelter(),
        ], []),
        new StudioPublicConditionGroup("access", "Доступність",
            [new StudioPublicConditionItem("access.lift", "Ліфт", IsOwn: false, Floor: 2)],
            ["Доступний туалет", "Тихий простір"]),
        new StudioPublicConditionGroup("own", "",
            [new StudioPublicConditionItem("Кіт Барсик", "Кіт Барсик", IsOwn: true)], []),
    ]);

    private static readonly StudioPublicNearby[] Metro400 = [new("Metro", 400)];

    private IRenderedComponent<StudioConditionsSheet> Render(StudioPublicHome home) =>
        Render<StudioConditionsSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug));

    [Fact]
    public void Groups_AreTheBoards_InItsOrder()
    {
        var cut = Render(Home(Some(), Metro400));

        Assert.Equal(["In the premises", "Nearby", "During an alarm"], cut.FindAll(".scs-group").Select(g => g.TextContent));
    }

    [Fact]
    public void InThePremises_AreTheCataloguesItems_InOrder_WithoutTheShelter()
    {
        var cut = Render(Home(Some()));

        var rows = cut.FindAll(".scs-group").First().NextElementSibling!.QuerySelectorAll(".scs-row");
        Assert.Equal(["Генератор", "Ліфт", "Кіт Барсик"], rows.Select(r => r.QuerySelector(".scs-name")!.TextContent));
        Assert.Contains("8", rows[0].QuerySelector(".scs-detail")!.TextContent);
        Assert.NotNull(rows[2].QuerySelector(".scs-own"));
        Assert.Null(rows[0].QuerySelector(".scs-own"));
    }

    [Fact]
    public void Accessibility_NamesWhatIsMissing_UnderThePremises()
    {
        var cut = Render(Home(Some()));

        var missing = Assert.Single(cut.FindAll(".scs-missing"));
        Assert.Contains("Доступний туалет", missing.TextContent);
        Assert.Contains("Тихий простір", missing.TextContent);
    }

    [Fact]
    public void Nearby_HoldsTheShelterInMinutes_WithItsPlace_AndTheMetroInMetres()
    {
        var cut = Render(Home(Some(), Metro400));

        var nearby = cut.FindAll(".scs-group")[1].NextElementSibling!.QuerySelectorAll(".scs-row");
        Assert.Equal(2, nearby.Length);
        Assert.Equal("Укриття", nearby[0].QuerySelector(".scs-name")!.TextContent);
        Assert.Contains("2", nearby[0].QuerySelector(".scs-value")!.TextContent);
        Assert.Equal("підвал", nearby[0].QuerySelector(".scs-where")!.TextContent.Trim());
        Assert.Equal("400 m", nearby[1].QuerySelector(".scs-value")!.TextContent);
    }

    [Fact]
    public void ShelterInsideTheBuilding_ZeroMinutes_IsNotRenderedAsZero()
    {
        var cut = Render(Home(Some(Shelter(minutes: 0))));

        var value = cut.FindAll(".scs-group")[1].NextElementSibling!.QuerySelector(".scs-value")!.TextContent;
        Assert.DoesNotMatch(@"\b0\b", value);
        Assert.False(string.IsNullOrWhiteSpace(value));
    }

    [Fact]
    public void Alarm_RuleAndItsThreshold_ForPauseAndShelter()
    {
        var cut = Render(Home(Some()));

        var rows = cut.FindAll(".scs-group").Last().NextElementSibling!.QuerySelectorAll(".scs-row");
        Assert.Equal(2, rows.Length);
        Assert.Equal("pause and shelter", rows[0].QuerySelector(".scs-value")!.TextContent);
        Assert.Contains("45", rows[1].QuerySelector(".scs-name")!.TextContent);
        Assert.Equal("we move it, the payment is kept", rows[1].QuerySelector(".scs-value")!.TextContent);
    }

    // Owner 2026-10-24: the space's own note on the alarm is shown, muted, as a second line under «Правило».
    [Fact]
    public void Alarm_TheSpacesNote_IsAMutedLineUnderTheRule_AndAbsentWhenThereIsNone()
    {
        var withNote = Render(Home(Some(Shelter(note: "Йдемо в підвал, двері зліва від входу"))));
        var list = withNote.FindAll(".scs-group").Last().NextElementSibling!;
        Assert.Equal(["scs-row", "scs-note", "scs-row"], list.Children.Select(c => c.ClassList.First()));
        Assert.Equal("Йдемо в підвал, двері зліва від входу", list.QuerySelector(".scs-note")!.TextContent);

        Assert.Empty(Render(Home(Some(Shelter(note: null)))).FindAll(".scs-note"));
        Assert.Empty(Render(Home(Some(Shelter(note: "   ")))).FindAll(".scs-note"));
    }

    // The control for the test above: the threshold belongs to «Пауза й укриття» only.
    [Theory]
    [InlineData("ContinueOnSite", "we continue on site")]
    [InlineData("Cancel", "we cancel")]
    public void Alarm_OtherOutcomes_HaveTheRuleAndNoThreshold(string outcome, string words)
    {
        var cut = Render(Home(Some(Shelter(outcome: outcome, transfer: null))));

        var rows = cut.FindAll(".scs-group").Last().NextElementSibling!.QuerySelectorAll(".scs-row");
        var rule = Assert.Single(rows);
        Assert.Equal(words, rule.QuerySelector(".scs-value")!.TextContent);
    }

    [Fact]
    public void AGroupWithNothingDeclared_IsNotDrawn()
    {
        // A shelter with no outcome and no metro: no «Під час тривоги» and no metro row.
        var noRule = Render(Home(Some(Shelter(outcome: null, transfer: null))));
        Assert.DoesNotContain("During an alarm", noRule.FindAll(".scs-group").Select(g => g.TextContent));
        Assert.Contains("Nearby", noRule.FindAll(".scs-group").Select(g => g.TextContent));

        // Only a metro, no amenities: «Поруч» alone.
        var metroOnly = Render(Home(null, Metro400));
        Assert.Equal(["Nearby"], metroOnly.FindAll(".scs-group").Select(g => g.TextContent));
    }

    [Fact]
    public void Address_HasTheLocality_NotTheLiftsFloor_AndARouteLinkByAddress()
    {
        var cut = Render(Home(Some()));

        Assert.Equal("вул. Сагайдачного, 12", cut.Find(".scs-street").TextContent);
        // The lift of Some() is on floor 2; a floor is a field of the address (#8443), not the lift's.
        Assert.Equal("Поділ", cut.Find(".scs-locality").TextContent);
        var href = cut.Find("a.scs-route").GetAttribute("href")!;
        Assert.StartsWith("https://www.google.com/maps/dir/?api=1&destination=", href);
        Assert.Contains(Uri.EscapeDataString("вул. Сагайдачного, 12, Поділ"), href);
    }

    // D52-P8 (board SpaceCond: «Поділ · 2 поверх»): the address's own «Уточнення» follows the locality; the route is a search for the POSTAL address, so it never carries a floor.
    [Fact]
    public void Address_SecondLineCarriesTheClarification_AndTheRouteDoesNot()
    {
        var cut = Render(Home(Some(), note: "2 поверх"));

        Assert.Equal("Поділ · 2 поверх", cut.Find(".scs-locality").TextContent);
        var href = cut.Find("a.scs-route").GetAttribute("href")!;
        Assert.Contains(Uri.EscapeDataString("вул. Сагайдачного, 12, Поділ"), href);
        Assert.DoesNotContain(Uri.EscapeDataString("2 поверх"), href);
    }

    [Fact]
    public void Address_WithAClarificationButNoLocality_StillDrawsIt()
    {
        var cut = Render(Home(Some(), locality: null, note: "двір, вхід 2"));

        Assert.Equal("двір, вхід 2", cut.Find(".scs-locality").TextContent);
    }

    [Fact]
    public void WithoutAStreet_ThereIsNoAddressBlock_AndNoRoute()
    {
        Assert.NotNull(Render(Home(Some())).FindAll(".scs-address").SingleOrDefault());

        var cut = Render(Home(Some(), street: null));
        Assert.Empty(cut.FindAll(".scs-address"));
        Assert.Empty(cut.FindAll("a.scs-route"));
    }

    // The tile and the sheet exist for amenities OR something near the studio — the metro alone is a declaration.
    [Fact]
    public void TheSheetExists_ForAmenitiesOrForSomethingNear_AndNotForNeither()
    {
        Assert.True(Home(Some()).HasConditionsSheet);
        Assert.True(Home(null, Metro400).HasConditionsSheet);
        Assert.False(Home(null).HasConditionsSheet);
        Assert.False(Home(new StudioPublicConditions([]), []).HasConditionsSheet);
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
