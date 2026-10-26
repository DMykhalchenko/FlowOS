using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Render-state guards for the public locale-density conversion form (#2635): the form / submitted /
// validation-failure-with-retry states are driven entirely by query parameters (static SSR + PRG), so
// they are testable by navigating and rendering. Mirrors RegisterFormStateTests.
public sealed class ConversionFormStateTests : FlowOSTestContext
{
    [Fact]
    public void Default_RendersAllFields_AndNoErrors()
    {
        Navigate("/bring-flowos");
        var cut = Render<ConversionFormPage>();

        Assert.NotNull(cut.Find("input[name=Name]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
        Assert.NotNull(cut.Find("input[name=City]"));
        Assert.Empty(cut.FindAll("select"));
        Assert.Equal(5, cut.FindAll("fieldset legend ~ .cf-chips input[type=radio][name=Discipline]").Count);
        var chosen = Assert.Single(cut.FindAll("input[name=Discipline][checked]"));
        Assert.Equal(string.Empty, chosen.GetAttribute("value"));
        Assert.NotNull(cut.Find("#cf-submit"));
        Assert.Empty(cut.FindAll(".cf-err"));
        Assert.Empty(cut.FindAll(".cf-done"));
    }

    [Fact]
    public void Error_ChecksTheChipTheVisitorHadPicked_AndOnlyThatOne()
    {
        Navigate("/bring-flowos");
        var values = Render<ConversionFormPage>().FindAll("input[name=Discipline]").Select(i => i.GetAttribute("value")!).ToArray();
        var picked = values[2];

        Navigate($"/bring-flowos?error=name&discipline={Uri.EscapeDataString(picked)}");
        var cut = Render<ConversionFormPage>();

        var checkedValues = cut.FindAll("input[name=Discipline][checked]").Select(i => i.GetAttribute("value")!).ToArray();
        Assert.Equal([picked], checkedValues);
    }

    [Fact]
    public void Done_RendersConfirmation_AndHidesForm()
    {
        Navigate("/bring-flowos?done=1");
        var cut = Render<ConversionFormPage>();

        Assert.NotNull(cut.Find(".cf-done"));
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void Error_MarksFailedFields_AndKeepsEnteredValues()
    {
        Navigate("/bring-flowos?error=name,city&name=Margaret&city=Lviv&email=you%40example.com&discipline=Yoga");
        var cut = Render<ConversionFormPage>();

        // Only the two named fields are marked invalid.
        Assert.Equal(2, cut.FindAll(".cf-field.err").Count);
        Assert.NotNull(cut.Find("#cf-name-err"));
        Assert.NotNull(cut.Find("#cf-city-err"));
        Assert.Empty(cut.FindAll("#cf-email-err"));

        // The retry state keeps everything the visitor already typed.
        Assert.Equal("Margaret", cut.Find("input[name=Name]").GetAttribute("value"));
        Assert.Equal("Lviv", cut.Find("input[name=City]").GetAttribute("value"));
        Assert.Equal("you@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    [Fact]
    public void RequestFormOff_KeepsTheEarlierForm()
    {
        Navigate("/bring-flowos");
        var cut = Render<ConversionFormPage>();

        Assert.Empty(cut.FindAll("input[name=Role]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
    }

    [Fact]
    public void RequestForm_DrawsTheBoardsFields_WithTheOwnerChosen_AndTheConsentLine()
    {
        RequestFormOn();
        Navigate("/bring-flowos");
        var cut = Render<ConversionFormPage>();

        var roles = cut.FindAll("input[name=Role]").Select(i => i.GetAttribute("value")!).ToArray();
        Assert.Equal(["owner", "teacher", "student"], roles);
        Assert.Equal(["owner"], cut.FindAll("input[name=Role][checked]").Select(i => i.GetAttribute("value")!).ToArray());
        Assert.NotNull(cut.Find("input[name=SpaceName]"));
        Assert.NotNull(cut.Find("input[name=City]"));
        Assert.NotNull(cut.Find("input[name=Contact]"));
        Assert.Empty(cut.FindAll("input[name=Email]"));
        Assert.Empty(cut.FindAll("input[name=Name]"));
        Assert.Empty(cut.FindAll("input[name=Discipline]"));
        Assert.Equal(3, cut.FindAll(".rq-next li").Count);
        Assert.NotNull(cut.Find(".rq-consent"));
        Assert.Empty(cut.FindAll(".rq-summary"));
    }

    [Fact]
    public void RequestFormError_NamesTheFailedFields_KeepsRoleSpaceAndCity_AndNeverTheContact()
    {
        RequestFormOn();
        Navigate("/bring-flowos?error=space,contact&role=teacher&space=Breath&city=Kyiv");
        var cut = Render<ConversionFormPage>();

        Assert.Equal(2, cut.FindAll(".rq-field.err").Count);
        Assert.NotNull(cut.Find("#cf-space-err"));
        Assert.NotNull(cut.Find("#cf-contact-err"));
        Assert.Empty(cut.FindAll("#cf-city-err"));
        Assert.Equal(["teacher"], cut.FindAll("input[name=Role][checked]").Select(i => i.GetAttribute("value")!).ToArray());
        Assert.Equal("Breath", cut.Find("input[name=SpaceName]").GetAttribute("value"));
        Assert.Equal("Kyiv", cut.Find("input[name=City]").GetAttribute("value"));
        Assert.Null(cut.Find("input[name=Contact]").GetAttribute("value"));
        Assert.Equal(2, cut.FindAll(".rq-summary a").Count);
    }

    [Theory]
    [InlineData("space", 1, "Conversion.Req.SummaryOne")]
    [InlineData("space,city", 2, "Conversion.Req.SummaryFew")]
    [InlineData("role,space,city,contact", 4, "Conversion.Req.SummaryFew")]
    public void RequestFormError_SummaryCountsTheFields(string error, int count, string key)
    {
        RequestFormOn();
        Navigate($"/bring-flowos?error={error}");
        var cut = Render<ConversionFormPage>();

        Assert.Equal(count, cut.FindAll(".rq-summary a").Count);
        var lead = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[key].Value;
        Assert.StartsWith(string.Format(lead, count), cut.Find(".rq-summary b").TextContent);
    }

    [Fact]
    public void RequestFormDone_ShowsTheConfirmation_AndAWayHome()
    {
        RequestFormOn();
        Navigate("/bring-flowos?done=1");
        var cut = Render<ConversionFormPage>();

        Assert.NotNull(cut.Find(".rq-done"));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal("/", cut.Find("a.rq-key").GetAttribute("href"));
    }

    private void RequestFormOn()
        => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.ConversionOwnerRequest));

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
