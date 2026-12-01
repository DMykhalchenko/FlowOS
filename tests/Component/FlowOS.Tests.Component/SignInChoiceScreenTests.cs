using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7363 (boards Welcome, WelcomePasskey, SignInMore; owner 18.11) — on a phone the door opens on a choice: «Телефон», «Ключ доступу»,
// the line for the other ways, UA · EN. «Телефон» leads to ?step=phone, a plain link, so the browser's Back returns to the choice.
// From 768 px the field and the ways stand in the open (board DeskSignIn): one DOM, CSS decides — so the open ways and the field
// are asserted to be in the same markup as the choice.
public sealed class SignInChoiceScreenTests : FlowOSTestContext
{
    private void Open(string path)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google", "Facebook"));
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost" + path);
    }

    [Fact]
    public void TheFirstState_IsTheChoice_WithPhoneAKeyAndTheLanguageSwitch()
    {
        Open("/account/sign-in?returnUrl=%2Fs%2Fdemo");

        var cut = Render<SignInPage>();

        Assert.NotNull(cut.Find("[data-testid=auth-welcome]"));
        var phone = cut.Find("[data-testid=welcome-phone]").GetAttribute("href");
        Assert.Contains("step=phone", phone);
        Assert.Contains("returnUrl=%2Fs%2Fdemo", phone);
        Assert.NotEmpty(cut.FindAll(".auth-welcome .aw-default[data-passkey=sign-in]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=welcome-faceid][data-passkey=sign-in]"));
        Assert.NotEmpty(cut.FindAll(".auth-welcome-lang"));
    }

    [Fact]
    public void TheDesktopDoor_StaysInTheSameMarkup_FieldAndOpenWays()
    {
        Open("/account/sign-in");

        var cut = Render<SignInPage>();

        Assert.NotNull(cut.Find("input[name=PhoneNumber]"));
        Assert.Contains("Continue with Google", cut.Find(".auth-ways").TextContent);
    }

    [Fact]
    public void TheNumberStep_HasNoChoice_AndABackLinkToItWithTheReturnAddressKept()
    {
        Open("/account/sign-in?step=phone&returnUrl=%2Fs%2Fdemo");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("[data-testid=auth-welcome]"));
        var back = cut.Find("[data-testid=auth-back]").GetAttribute("href");
        Assert.DoesNotContain("step=", back);
        Assert.Contains("returnUrl=%2Fs%2Fdemo", back);
    }

    [Fact]
    public void ARefusal_IsAnsweredOnTheNumberStep_NotOnTheChoice()
    {
        Open("/account/sign-in?error=invalid&phone=%2B380671234567");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("[data-testid=auth-welcome]"));
        Assert.NotEmpty(cut.FindAll("[data-testid=auth-back]"));
    }

    [Fact]
    public void TheCodeStep_HasNeitherChoiceNorBack()
    {
        Open("/account/sign-in?phase=code");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("[data-testid=auth-welcome]"));
        Assert.Empty(cut.FindAll("[data-testid=auth-back]"));
    }

    [Fact]
    public void TheOtherWaysLine_OpensTheSheet_WithoutAPasskeyRow_AndWithGoogleAndEmail()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();

        cut.Find("[data-testid=welcome-more]").Click();

        var sheet = cut.WaitForElement(".ws-sheet");
        Assert.Empty(sheet.QuerySelectorAll("[data-passkey=sign-in]"));
        Assert.Contains("Google", sheet.TextContent);
        Assert.Contains("Facebook", sheet.TextContent);
        Assert.Contains("E-mail", sheet.TextContent);
    }


    // D52-X52 / D52-X51 (#10524, #10525) — the sheet's footnote is the board SignInMore's: the phone for the space is optional and left at the booking,
    // it does not promise that a booking will ask for one.
    [Fact]
    public void TheOtherWaysSheet_SaysThePhoneIsLeftAtTheBooking_NotAskedFor()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();

        cut.Find("[data-testid=welcome-more]").Click();

        var sheet = cut.WaitForElement(".ws-sheet");
        Assert.Contains("You can leave a phone number for the space when you book.", sheet.TextContent);
        Assert.DoesNotContain("we will ask then", sheet.TextContent);
    }

    // #11882 (D32-Y1) — the line names exactly the ways its sheet shows: no Telegram here (the bot is not configured), Google and Facebook (their schemes are), e-mail.
    [Fact]
    public void TheOtherWaysLine_NamesExactlyTheWaysTheSheetShows()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();

        Assert.Equal("More ways · Google, Facebook, e-mail", cut.Find("[data-testid=welcome-more]").TextContent);

        cut.Find("[data-testid=welcome-more]").Click();
        var sheet = cut.WaitForElement(".ws-sheet");
        Assert.DoesNotContain("Telegram", sheet.TextContent);
    }

    // #11167 — the «E-mail» row of that sheet is a link to this same page with ?method=email: the component is kept and only its query changes, so the e-mail sheet must open from the new
    // parameters (it opened only at initialization, and the person stood on the same phone step: Android, staging, 22.11).
    [Fact]
    public void TheEmailRowOfTheWaysSheet_OpensTheEmailSheet_OnTheSamePage()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();
        cut.Find("[data-testid=welcome-more]").Click();
        cut.WaitForElement(".ws-sheet");
        Assert.Empty(cut.FindAll("#af-email"));

        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/sign-in?method=email&returnUrl=%2F");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#af-email")));
        Assert.Empty(cut.FindAll(".ws-sheet"));
    }

    // #11167 — the choice screen hides every `.auth-fields`, the e-mail sheet's form included: with the sheet open the view must not be the choice screen, or the sheet stands empty (a 50px strip at the foot).
    [Fact]
    public void WhileTheEmailSheetIsOpenFromTheWaysSheet_TheViewIsNotTheChoiceScreen()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();
        Assert.Contains("auth-view--choose", cut.Find(".auth-view").ClassName);

        cut.Find("[data-testid=welcome-more]").Click();
        cut.WaitForElement(".ws-sheet").QuerySelector("a.ws-row[href*='method=email']")!.Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#af-email")));
        Assert.DoesNotContain("auth-view--choose", cut.Find(".auth-view").ClassName);

        cut.Find(".auth-scrim").Click();
        cut.WaitForAssertion(() => Assert.Contains("auth-view--choose", cut.Find(".auth-view").ClassName));
    }

    // #11167 (review of #11187) — the same URL twice: E-mail → the sheet opens → it is closed → «Інші способи» → E-mail again. The row is a handler on this page, so it needs no change of URL to work a second time.
    [Fact]
    public void TheEmailRow_WorksASecondTime_AfterTheEmailSheetWasClosed()
    {
        Open("/account/sign-in");
        var cut = Render<SignInPage>();

        cut.Find("[data-testid=welcome-more]").Click();
        cut.WaitForElement(".ws-sheet").QuerySelector("a.ws-row[href*='method=email']")!.Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#af-email")));
        Assert.Empty(cut.FindAll(".ws-sheet"));

        cut.Find(".auth-scrim").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#af-email")));

        cut.Find("[data-testid=welcome-more]").Click();
        cut.WaitForElement(".ws-sheet").QuerySelector("a.ws-row[href*='method=email']")!.Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#af-email")));
        Assert.Empty(cut.FindAll(".ws-sheet"));
    }
}
