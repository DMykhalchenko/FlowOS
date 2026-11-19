using FlowOS.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Render-state guards for the public conversion form of /bring-flowos (boards BringFlowOS / BringFlowOSError / BringFlowOSDone, #7575): the form / submitted /
// validation-failure-with-retry states are driven entirely by query parameters (static SSR + PRG), so
// they are testable by navigating and rendering. Mirrors RegisterFormStateTests.
public sealed class ConversionFormStateTests : FlowOSTestContext
{
    [Fact]
    public void RequestForm_DrawsTheBoardsFields_WithTheOwnerChosen_AndTheConsentLine()
    {
        Navigate("/bring-flowos");
        var cut = Render<ConversionFormPage>();

        var roles = cut.FindAll("input[name=Role]").Select(i => i.GetAttribute("value")!).ToArray();
        Assert.Equal(["owner", "teacher", "student"], roles);
        Assert.Equal(["owner"], cut.FindAll("input[name=Role][checked]").Select(i => i.GetAttribute("value")!).ToArray());
        Assert.NotNull(cut.Find("input[name=SpaceName]"));
        Assert.NotNull(cut.Find("input[name=City]"));
        Assert.NotNull(cut.Find("input[name=Contact]"));
        // The earlier locale-density form (name, e-mail, discipline chips) is gone from the page (#10828 layer 6b).
        Assert.Empty(cut.FindAll("input[name=Email]"));
        Assert.Empty(cut.FindAll("input[name=Name]"));
        Assert.Empty(cut.FindAll("input[name=Discipline]"));
        Assert.Empty(cut.FindAll(".cf-form, .cf-done"));
        Assert.Equal(3, cut.FindAll(".rq-next li").Count);
        Assert.NotNull(cut.Find(".rq-consent"));
        Assert.Empty(cut.FindAll(".rq-summary"));
    }

    [Fact]
    public void RequestFormError_NamesTheFailedFields_KeepsRoleSpaceAndCity_AndNeverTheContact()
    {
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
        Navigate($"/bring-flowos?error={error}");
        var cut = Render<ConversionFormPage>();

        Assert.Equal(count, cut.FindAll(".rq-summary a").Count);
        var lead = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[key].Value;
        Assert.StartsWith(string.Format(lead, count), cut.Find(".rq-summary b").TextContent);
    }

    [Fact]
    public void RequestFormDone_ShowsTheConfirmation_AndAWayHome()
    {
        Navigate("/bring-flowos?done=1");
        var cut = Render<ConversionFormPage>();

        Assert.NotNull(cut.Find(".rq-done"));
        Assert.Empty(cut.FindAll("form"));
        Assert.Equal("/", cut.Find("a.rq-key").GetAttribute("href"));
    }

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
