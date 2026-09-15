using FlowOS.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Render-state guards for the public feedback form (#4153): the form / submitted /
// validation-failure-with-retry states are driven entirely by query parameters (static SSR + PRG), so
// they are testable by navigating and rendering. Mirrors ConversionFormStateTests.
public sealed class FeedbackFormStateTests : FlowOSTestContext
{
    [Fact]
    public void Default_RendersAllFields_AndNoErrors()
    {
        Navigate("/feedback");
        var cut = Render<FeedbackPage>();

        Assert.NotNull(cut.Find("input[name=Name]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
        Assert.NotNull(cut.Find("textarea[name=Message]"));
        Assert.NotNull(cut.Find("#fb-submit"));
        Assert.Empty(cut.FindAll(".fb-err"));
        Assert.Empty(cut.FindAll(".fb-done"));
    }

    // #5604 — email is now required for an anonymous visitor (no other way to be reached).
    [Fact]
    public void Default_EmailFieldIsRequired()
    {
        Navigate("/feedback");
        var cut = Render<FeedbackPage>();

        Assert.True(cut.Find("input[name=Email]").HasAttribute("required"));
    }

    [Fact]
    public void Done_RendersConfirmation_AndHidesForm()
    {
        Navigate("/feedback?done=1");
        var cut = Render<FeedbackPage>();

        Assert.NotNull(cut.Find(".fb-done"));
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void Error_MarksFailedField_AndKeepsEnteredValues()
    {
        Navigate("/feedback?error=message&name=Margaret&email=you%40example.com&message=");
        var cut = Render<FeedbackPage>();

        Assert.Single(cut.FindAll(".fb-field.err"));
        Assert.NotNull(cut.Find("#fb-message-err"));
        Assert.Empty(cut.FindAll("#fb-name-err"));
        Assert.Empty(cut.FindAll("#fb-email-err"));

        // The retry state keeps everything the visitor already typed.
        Assert.Equal("Margaret", cut.Find("input[name=Name]").GetAttribute("value"));
        Assert.Equal("you@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
