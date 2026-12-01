using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5205 — the code step ASKS for the name. Before this, the endpoint fell back to `?? email` when the
// provider sent no ClaimTypes.Name, and StudentProfile.Provision refuses an empty display name, so that
// fallback was the only way the flow could finish: the account was permanently named by its own email
// address. These tests pin the field's existence, its prefill, and where the focus lands — the last one
// because a required field the person never sees focused is how a form gets submitted empty.
public sealed class CompletePhoneSignupNameFieldTests : FlowOSTestContext
{
    // #11917 — the number the code went to rides the sealed cookie of the send, never the address.
    private IRenderedComponent<CompletePhoneSignupPage> RenderCodeStep(string query = "", string? cookiePhone = "+380501234567")
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/complete-phone-signup-form?phase=code{query}");

        var http = CodeStepCookieHttp.For(Services, FlowOS.Web.Account.CodeStepPhoneCookie.PhoneSignup, cookiePhone);
        return Render<CompletePhoneSignupPage>(p => p.AddCascadingValue(http));
    }

    [Fact]
    public void CodeStep_NamesTheNumberOfTheCookie_AndPostsIt()
    {
        var cut = RenderCodeStep();

        Assert.Equal("+380501234567", cut.Find("input[name=PhoneNumber]").GetAttribute("value"));
        Assert.Contains("+380501234567", cut.Find(".signin-subtitle").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CodeStep_IgnoresAPhoneInTheAddress_AndWithoutTheCookieIsTheNumberStep()
    {
        var cut = RenderCodeStep("&phone=%2B380509998877", cookiePhone: null);

        Assert.Empty(cut.FindAll("input[name=Code]"));
        Assert.DoesNotContain("380509998877", cut.Find("input[name=PhoneNumber]").GetAttribute("value") ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void CodeStep_AsksForTheName_AndItIsRequired()
    {
        var cut = RenderCodeStep();

        var name = cut.Find("input[name=FullName]");
        Assert.NotNull(name.GetAttribute("required"));
    }

    // The column is character varying(200); the attribute is what stops a browser from sending more, and
    // the endpoint is what stops everything else. Pinned because the neighbouring Code field declares its
    // own MaxLength, so an unbounded name reads as intentional rather than as an omission.
    [Fact]
    public void CodeStep_BoundsTheNameToTheColumnWidth()
    {
        var cut = RenderCodeStep();

        Assert.Equal("200", cut.Find("input[name=FullName]").GetAttribute("maxlength"));
    }

    [Fact]
    public void CodeStep_PrefillsTheNameFromTheProvidersClaim()
    {
        var cut = RenderCodeStep("&fullname=Provider%20Supplied%20Name");

        Assert.Equal("Provider Supplied Name", cut.Find("input[name=FullName]").GetAttribute("value"));
    }

    // With nothing to prefill, the name is the first thing to fill in, so it takes the autofocus; with a
    // prefill the code does, because the name is then a glance rather than a task. Both halves are
    // asserted in each case: the first version of this change moved autofocus OFF the code and never put
    // it on the name, so the step had none at all — invisible to a screenshot, caught by the #5205 probe.
    [Fact]
    public void CodeStep_AutofocusesTheName_WhenThereIsNothingToPrefill()
    {
        var cut = RenderCodeStep();

        Assert.NotNull(cut.Find("input[name=FullName]").GetAttribute("autofocus"));
        Assert.Null(cut.Find("input[name=Code]").GetAttribute("autofocus"));
    }

    [Fact]
    public void CodeStep_AutofocusesTheCode_WhenTheNameIsPrefilled()
    {
        var cut = RenderCodeStep("&fullname=Provider%20Supplied%20Name");

        Assert.NotNull(cut.Find("input[name=Code]").GetAttribute("autofocus"));
        Assert.Null(cut.Find("input[name=FullName]").GetAttribute("autofocus"));
    }

    [Fact]
    public void CodeStep_RendersTheMissingNameRefusal_AsThePagesOwnSentence()
    {
        var cut = RenderCodeStep("&error=display_name_required");

        var banner = cut.Find(".signin-error");
        Assert.Contains("name", banner.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("display_name_required", banner.TextContent);
    }
}
