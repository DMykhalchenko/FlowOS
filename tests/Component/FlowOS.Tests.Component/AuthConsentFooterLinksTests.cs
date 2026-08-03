using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// Regression cover for #3540. The auth screen told every user that continuing accepted "the Terms and
/// Privacy Policy" — while neither document existed anywhere in the product, and the sentence was flat
/// text that did not even link out. Consent was being collected against something unreadable.
/// </summary>
/// <remarks>
/// The assertion that matters is on the ANCHORS, not on the sentence. A test that only checked the
/// wording would have passed happily for the entire life of the defect: the words were always there.
/// </remarks>
public sealed class AuthConsentFooterLinksTests : FlowOSTestContext
{
    public AuthConsentFooterLinksTests()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    [Fact]
    public void SignIn_ConsentLine_LinksToBothDocuments()
    {
        var cut = Render<SignInPage>();

        var hrefs = cut.FindAll(".auth-foot a").Select(a => a.GetAttribute("href")).ToArray();

        Assert.Contains("/privacy", hrefs);
        Assert.Contains("/terms", hrefs);
    }

    // /account/register redirects into this same screen in register mode, which is the surface the bug
    // was reported against — the consent line must be linked there too, not only on sign-in.
    [Fact]
    public void Register_ConsentLine_LinksToBothDocuments()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/sign-in?mode=register");

        var cut = Render<SignInPage>();

        var hrefs = cut.FindAll(".auth-foot a").Select(a => a.GetAttribute("href")).ToArray();

        Assert.Contains("/privacy", hrefs);
        Assert.Contains("/terms", hrefs);
    }

    [Fact]
    public void ConsentLine_StillReadsAsOneSentence()
    {
        var cut = Render<SignInPage>();

        var text = cut.Find(".auth-foot").TextContent;

        // The links are woven into the sentence, not appended as two bare URLs after it.
        Assert.Contains("By continuing", text);
        Assert.Contains("Terms", text);
        Assert.Contains("Privacy Policy", text);
        Assert.DoesNotContain("{0}", text);
        Assert.DoesNotContain("{1}", text);
    }
}
