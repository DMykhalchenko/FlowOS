using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5523 — the way OUT of `phone_held_by_another_sign_in` is "sign in with email and password, then
// adopt the number from Settings", and the person is standing on this door when they hit it. The
// email/password sheet already existed (DEC-121 (its SMS-only ruling 2 is DEC-122's); a row on the door since DEC-156); left closed on this
// error, the copy points at a control the person has to go find on their own. This suite asserts the
// door opens straight to it instead, and that ReturnUrl is only ever DEFAULTED, never overridden.
public sealed class SignInPhoneHeldRefusalOpensEmailSheetTests : FlowOSTestContext
{
    private IRenderedComponent<SignInPage> RenderAt(string query)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/account/sign-in{query}");
        return Render<SignInPage>();
    }

    [Fact]
    public void ThePhoneHeldRefusal_OpensTheEmailSheetDirectly()
    {
        var cut = RenderAt("?error=phone_held_by_another_sign_in");

        // The sheet's email/password detail — a person who has just been told "sign in with your email and
        // password" should not have to pick that option again. The sheet holds nothing else (DEC-156).
        Assert.NotEmpty(cut.FindAll("#af-email"));
        Assert.Empty(cut.FindAll(".auth-sheet .auth-prov"));
    }

    // Control: an ordinary visit, and an unrelated refusal, must not pre-open a sheet nobody asked for.
    [Theory]
    [InlineData("")]
    [InlineData("?error=phone_already_registered")]
    [InlineData("?error=phone_split_across_accounts")]
    public void AnyOtherState_LeavesTheSheetClosed(string query)
    {
        var cut = RenderAt(query);

        Assert.Empty(cut.FindAll("#af-email"));
    }

    [Fact]
    public void WithNoReturnUrlOfItsOwn_DefaultsIntoSecuritySettings()
    {
        var cut = RenderAt("?error=phone_held_by_another_sign_in");

        var hidden = cut.Find("#af-email input[name=ReturnUrl]");
        Assert.Equal("/me/settings?active=security", hidden.GetAttribute("value"));
    }

    // A real errand (#5448's booking ReturnUrl) must survive the refusal rather than being silently
    // swapped for Settings — the person still wants to finish what they came here to do.
    [Fact]
    public void WithAnExistingReturnUrl_LeavesItUntouched()
    {
        var cut = RenderAt("?error=phone_held_by_another_sign_in&ReturnUrl=%2Fs%2Fstudio%2Fbook%2Fslot-1");

        var hidden = cut.Find("#af-email input[name=ReturnUrl]");
        Assert.Equal("/s/studio/book/slot-1", hidden.GetAttribute("value"));
    }
}
