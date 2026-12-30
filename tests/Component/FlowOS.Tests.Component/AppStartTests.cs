// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #13846 — the app's screen before the sign-in (boards AppStart, AppStartError).
public sealed class AppStartTests : FlowOSTestContext
{
    private readonly List<string> _opened = [];
    private int _signIns;

    private IRenderedComponent<AppStart> Draw(bool asking = false, bool failed = false) => Render<AppStart>(p => p
        .Add(s => s.Asking, asking)
        .Add(s => s.Failed, failed)
        .Add(s => s.OnSignIn, EventCallback.Factory.Create(this, () => _signIns++))
        .Add(s => s.OnElsewhere, EventCallback.Factory.Create<string>(this, _opened.Add)));

    [Fact]
    public void OneKey_SignsIn_AndNoFailureIsSaid()
    {
        var cut = Draw();

        cut.Find(".as-key").Click();

        Assert.Equal(1, _signIns);
        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Equal(2, cut.FindAll(".flow-lang-opt").Count);
    }

    [Fact]
    public void ASignInThatDidNotComplete_IsSaid_AndTheKeyStands()
    {
        var cut = Draw(failed: true);

        Assert.NotEmpty(cut.Find("[role=alert]").TextContent.Trim());
        cut.Find(".as-key").Click();
        Assert.Equal(1, _signIns);
    }

    [Fact]
    public void WhileItIsNotKnownWhoThePersonIs_NobodyIsInvitedToSignIn()
    {
        var cut = Draw(asking: true, failed: true);

        Assert.NotNull(cut.Find(".flow-wordmark"));
        Assert.Empty(cut.FindAll("button, a, [role=alert]"));
    }

    [Theory]
    [InlineData("uk", "/privacy")]
    [InlineData("en", "/en/privacy")]
    public void ThePrivacyPolicy_OpensInTheLanguageOfTheApp(string language, string address)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        try
        {
            foreach (var link in Draw().FindAll("[data-testid=app-legal] a"))
                link.Click();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal([address, "/data-deletion"], _opened);
    }
}
