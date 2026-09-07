using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5201 — the sign-in banner must render only strings this product authored. An arm above `_ => null`
// used to echo an unrecognised `?error=` value, so text chosen by whoever composed the link appeared as
// the product's own message, in its own error styling, on the authentication surface (measured live on
// staging and on production 2026-09-06). The known-code case is the control: it proves the banner still
// renders, so an all-quiet banner cannot pass this suite by being broken outright.
public sealed class SignInErrorBannerTests : FlowOSTestContext
{
    private const string BogusCode = "zenbook_bogus_control";

    // Scoped to the banner element, not to `cut.Markup`: the page carries its own query string forward
    // into the mode-toggle link and the provider challenge URLs, so the code legitimately reappears
    // there (URL-escaped) in a place the caller already controls. Asserting over the whole markup fails
    // on that and says nothing about the banner — measured while writing this test.

    private IRenderedComponent<SignInPage> RenderWithError(string error)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?error={error}");

        return Render<SignInPage>();
    }

    [Fact]
    public void UnrecognisedErrorCode_RendersNoBanner()
    {
        var cut = RenderWithError(BogusCode);

        Assert.Empty(cut.FindAll(".auth-error"));
    }

    [Fact]
    public void KnownErrorCode_RendersTheProductsOwnSentence()
    {
        var cut = RenderWithError("email_not_confirmed");

        var banner = cut.Find(".auth-error");
        Assert.Contains("This address has not been confirmed yet", banner.TextContent);
        Assert.DoesNotContain("email_not_confirmed", banner.TextContent);
    }

    // #5286 — the Telegram door's two refusals. They redirect here from TelegramSignInEndpoints and had
    // no copy, so UnrecognisedErrorCode_RendersNoBanner above describes exactly what a person saw after
    // pressing a Telegram sign-in: nothing. The bogus-code test is this one's control — it proves the
    // banner is absent for an unknown code, so a banner appearing here is the copy and not a catch-all.
    [Theory]
    [InlineData("telegram_unavailable", "not available on this installation")]
    [InlineData("telegram_session_lost", "Start it again here")]
    public void ATelegramSignInRefusal_RendersItsOwnMessage(string code, string expected)
    {
        var cut = RenderWithError(code);

        var banner = cut.Find(".auth-error");
        Assert.Contains(expected, banner.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(code, banner.TextContent, StringComparison.Ordinal);
    }

    // The two must not read alike: «unavailable» is nobody's doing and nothing retries it, «session
    // lost» is recoverable by starting again in this browser. Asserting each renders SOMETHING would
    // pass if a later change collapsed them onto one key, which is the way this regresses.
    [Fact]
    public void TheTwoTelegramRefusals_DoNotShareAMessage()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        string Banner(string code)
        {
            Services.GetRequiredService<NavigationManager>()
                .NavigateTo($"http://localhost/account/sign-in?error={code}");
            return Render<SignInPage>().Find(".auth-error").TextContent;
        }

        Assert.NotEqual(Banner("telegram_unavailable"), Banner("telegram_session_lost"));
    }

    // The register door forwards its own query here rather than rendering a banner of its own
    // (RegisterPage.razor), so a value delivered through /account/register reaches the same sink.
    [Fact]
    public void UnrecognisedErrorCode_RendersNoBanner_InRegisterMode()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?mode=register&error={BogusCode}");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll(".auth-error"));
    }

    // #5236 — the registration code step's own refusals. They reached this switch with no arm at all, so
    // every one of them fell to `_ => null` and the code step came back with an empty box and NO message:
    // a mistyped code was indistinguishable from the submit having done nothing. The bogus-code test
    // above is the control that this is not simply "the banner always renders".
    [Theory]
    [InlineData("otp_incorrect", "code is incorrect")]
    [InlineData("otp_expired", "has expired")]
    [InlineData("otp_attempts_exceeded", "Too many incorrect attempts")]
    [InlineData("otp_not_found", "couldn't find a pending code")]
    [InlineData("otp_already_used", "already been used")]
    [InlineData("otp_code_required", "enter the code")]
    [InlineData("otp_send_failed", "Could not send a verification code")]
    [InlineData("otp_unavailable", "cannot be sent right now")]
    public void ARegistrationOtpFailure_RendersAMessage(string code, string expected)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?mode=register&phase=code&phone=%2B380681115236&error={code}");

        var cut = Render<SignInPage>();

        var banner = cut.Find(".auth-error");
        Assert.Contains(expected, banner.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(code, banner.TextContent, StringComparison.Ordinal);
    }

    // #5278 — the two OTP send refusals must not read alike. `auth.sms_provider_not_configured` (the
    // SMS provider has no credential, so NOBODY can sign in through the only door DEC-121 left) and
    // `auth.phone_otp_send_failed` (one send lost in transit) shared a single copy key, so a total,
    // permanent outage was presented as a blip with a «try again» invitation — a retry that could never
    // succeed. Asserting they merely render SOMETHING would pass on the collapsed version too, so this
    // asserts they differ, which is the only shape that can fail if they are merged again.
    [Fact]
    public void AnUnavailableChannelAndALostSend_DoNotShareTheSameMessage()
    {
        // Registered ONCE: bUnit seals its service provider on the first render, so registering inside
        // the helper throws on the second call rather than telling you anything about the banner.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        string Banner(string code)
        {
            Services.GetRequiredService<NavigationManager>()
                .NavigateTo($"http://localhost/account/sign-in?mode=register&phase=code&phone=%2B380681115278&error={code}");

            return Render<SignInPage>().Find(".auth-error").TextContent;
        }

        var unavailable = Banner("otp_unavailable");
        var sendFailed = Banner("otp_send_failed");

        Assert.NotEqual(sendFailed, unavailable);
        // The outage copy must not invite the retry that cannot work; the transient one still may.
        Assert.DoesNotContain("try again", unavailable, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("try again", sendFailed, StringComparison.OrdinalIgnoreCase);
    }

    // #5236 — the code step's hint renders the PARSED number, never the raw `?phone=`. Whoever composes
    // the link chooses that string, and echoing it made this screen assert "we sent a code to <anything>"
    // in the product's own voice with nothing sent — the same echo class the banner arm above was
    // removed for. The parsing case is the control: it proves the hint can still render.
    [Fact]
    public void TheCodeStepHint_DoesNotEchoAnUnparseablePhone()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/sign-in?mode=register&phase=code&phone=call%20this%20number%20now");

        var cut = Render<SignInPage>();

        Assert.DoesNotContain("call this number now", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".auth-hint[role=status]"));
        // Still the code step, so the absence above is not the whole page having failed to render.
        Assert.Single(cut.FindAll("input[name=Code]"));
    }

    [Fact]
    public void TheCodeStepHint_RendersTheParsedNumber()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/sign-in?mode=register&phase=code&phone=%2B380681115236");

        var cut = Render<SignInPage>();

        Assert.Contains("+380681115236", cut.Find(".auth-hint[role=status]").TextContent, StringComparison.Ordinal);
    }
}
