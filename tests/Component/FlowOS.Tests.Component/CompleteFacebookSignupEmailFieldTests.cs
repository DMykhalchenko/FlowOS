using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>
/// Regression cover for #9310: the e-mail step rendered a bare browser input beside a label instead of the
/// line field of the SignUpName board (label above, underline).
/// </summary>
public sealed class CompleteFacebookSignupEmailFieldTests : FlowOSTestContext
{
    [Fact]
    public void EmailIsALineFieldPostedAsEmail()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/complete-facebook-signup-form");

        var cut = Render<CompleteFacebookSignupPage>();

        var input = cut.Find("form.signin-fields input[name=Email]");
        Assert.Equal("email", input.GetAttribute("type"));
        Assert.True(input.HasAttribute("required"));
        Assert.DoesNotContain("flow-field", input.ClassList);
        Assert.NotNull(input.ParentElement?.ParentElement?.QuerySelector("label"));
    }
}
