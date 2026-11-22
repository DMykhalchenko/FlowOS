// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #11161 — iOS standalone (installed PWA) focuses an autofocused field without a gesture and shows no keyboard, so the door's number
// field must be focused by the person's own tap.
public sealed class SignInNoAutofocusTests : FlowOSTestContext
{
    [Fact]
    public void PhoneStep_PhoneField_HasNoAutofocus()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/sign-in");

        var cut = Render<SignInPage>();

        var field = cut.Find("input[name=PhoneNumber]");
        Assert.False(field.HasAttribute("autofocus"));
        Assert.Empty(cut.FindAll("[autofocus]"));
    }
}
