using System.Security.Claims;
using FlowOS.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7596 (D38-F1/F2/K-F1/K-F2, boards FeedbackForm, FeedbackSent): the public form takes the type, answers by e-mail, offers the hand-over only with a space, and its sent screen carries the numbers.
public sealed class FeedbackPageTests : FlowOSTestContext
{
    private void NavigateTo(string route) => Services.GetRequiredService<NavigationManager>().NavigateTo(route);

    [Fact]
    public void AnAnonymousVisitor_CannotChooseNoReplyOrTelegram_AndEmailIsTheChosenChannel()
    {
        NavigateTo("/feedback");

        var cut = Render<FeedbackPage>();

        var disabled = cut.FindAll("input[type=radio][disabled]").Select(e => e.GetAttribute("value")).ToList();
        Assert.Equal(["Telegram", "None"], disabled);
        var email = cut.Find("input[name=replyChannel]");
        Assert.Equal("Email", email.GetAttribute("value"));
        Assert.NotNull(email.GetAttribute("checked"));
        Assert.NotNull(cut.Find("input[name=Email]").GetAttribute("required"));
        Assert.Equal(3, cut.FindAll("input[name=kind]").Count);
    }

    [Fact]
    public void WithoutAContextParameter_ThereIsNoHandOverTick()
    {
        NavigateTo("/feedback");

        var cut = Render<FeedbackPage>();

        Assert.Empty(cut.FindAll("input[name=handOver]"));
        Assert.Empty(cut.FindAll(".fb-context"));
    }

    [Fact]
    public void WithASpaceParameter_TheTickNamesTheSpace_AndTheContextLineIsShown()
    {
        var space = Guid.NewGuid();
        NavigateTo($"/feedback?space={space}&spaceName=Yoga&screen=Payment");

        var cut = Render<FeedbackPage>();

        Assert.Single(cut.FindAll("input[name=handOver]"));
        Assert.Contains("Yoga", cut.Find(".fb-handover-k").TextContent);
        Assert.Equal(space.ToString(), cut.Find("input[name=space]").GetAttribute("value"));
        Assert.Contains("Payment", cut.Find(".fb-context").TextContent);
    }

    [Fact]
    public void TheSentScreen_ShowsTheNumber_TheShortTrace_AndWhatWasHandedOver()
    {
        NavigateTo("/feedback?done=1&n=2041&ch=Email&trace=7f3a91c2d4e5f6a7b8c9d0e1f2a3b4c5&handed=1&spaceName=Yoga");

        var cut = Render<FeedbackPage>();

        var facts = cut.FindAll(".fb-fact").Select(e => e.TextContent).ToList();
        Assert.Equal(3, facts.Count);
        Assert.Contains("F-2041", facts[0]);
        Assert.Contains("7f3a-91c2", facts[1]);
        Assert.Contains("Yoga", cut.Find(".fb-done-body").TextContent);
    }

    [Fact]
    public void TheSentScreen_WithoutAHandOver_HasNoSpaceFact()
    {
        NavigateTo("/feedback?done=1&n=7&ch=Email");

        var cut = Render<FeedbackPage>();

        Assert.Single(cut.FindAll(".fb-fact"));
    }

    [Fact]
    public void ASignedInVisitor_IsSentToTheirOwnForm_KeepingTheContext()
    {
        NavigateTo("/feedback?screen=Payment");
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "a")], "test")) };

        Render<Microsoft.AspNetCore.Components.CascadingValue<HttpContext>>(p => p
            .Add(c => c.Value, http)
            .AddChildContent<FeedbackPage>());

        Assert.EndsWith("/me/feedback?screen=Payment", Services.GetRequiredService<NavigationManager>().Uri);
    }
}
