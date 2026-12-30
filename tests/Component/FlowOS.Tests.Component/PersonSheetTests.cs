// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Shell;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// #13842 — the person alone over the page, for a host that draws none of the pages behind the keys. The web's own card is held by LauncherSheetTests.
public sealed class PersonSheetTests : FlowOSTestContext
{
    private static readonly PersonFacts Maria = new("Марія Бондар", "М", Email: "maria@example.com");

    private readonly List<string> _opened = [];
    private int _closed;
    private int _signedOut;

    private IRenderedComponent<PersonSheet> Draw(PersonFacts? person, bool signingOut = false)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        return Render<PersonSheet>(p => p
            .Add(s => s.Person, person)
            .Add(s => s.PublicHost, "flowos.in.ua")
            .Add(s => s.SigningOut, signingOut)
            .Add(s => s.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .Add(s => s.OnElsewhere, EventCallback.Factory.Create<string>(this, _opened.Add))
            .Add(s => s.OnSignOut, EventCallback.Factory.Create(this, () => _signedOut++)));
    }

    [Fact]
    public void TheCard_SaysThePerson_AsTheBoardDoes()
    {
        var cut = Draw(Maria);

        Assert.Equal("Марія Бондар", cut.Find(".dp-name").TextContent.Trim());
        Assert.Equal("maria@example.com", cut.Find(".dp-mail").TextContent.Trim());
        Assert.Equal("М", cut.Find(".dp-initial").TextContent.Trim());
        Assert.NotNull(cut.Find(".flow-theme-switch"));
        Assert.NotNull(cut.Find(".flow-lang-switch"));
    }

    [Fact]
    public void TheKeysOfPagesTheHostDoesNotDraw_AreHandedToIt()
    {
        var cut = Draw(new PersonFacts(string.Empty, "M"));

        cut.Find("a.dp-btn[href='/settings?active=notifications']").Click();
        cut.Find("a.dp-btn[href='/settings']").Click();
        var name = cut.Find("[data-testid=menu-name-missing]");
        name.Click();

        Assert.Equal(["/settings?active=notifications", "/settings", name.GetAttribute("href")!], _opened);
        Assert.Equal(0, _closed);
    }

    [Fact]
    public void ATeachersPublicPage_IsWrittenWithTheProductsHost_NotTheHostsOwnAddress()
    {
        var cut = Draw(Maria with { Teaches = true, City = "Київ", PublicHref = "/p/maria" });

        Assert.StartsWith("flowos.in.ua/p/maria", cut.Find(".dp-link").TextContent.Trim());
        Assert.EndsWith(" · Київ", cut.Find(".dp-eyebrow").TextContent.Trim());
        Assert.Empty(cut.FindAll(".dp-mail"));
    }

    // Board AppMe: a store asks that both can be reached from the app; the pages are the website's, so the host opens them.
    [Fact]
    public void UnderTheCard_ThePrivacyPolicy_AndTheDeletionOfTheAccount_AreHandedToTheHost()
    {
        var links = Draw(Maria).FindAll("[data-testid=app-legal] a");

        links[0].Click();
        links[1].Click();

        // Which language it opens in is AppStartTests' question.
        Assert.EndsWith("/privacy", _opened[0]);
        Assert.Equal("/data-deletion", _opened[1]);
        Assert.Equal(0, _closed);
    }

    [Fact]
    public void TheSignOut_IsTheHosts_AndCannotBePressedTwice()
    {
        Draw(Maria).Find("form.dp-out").Submit();
        Assert.Equal(1, _signedOut);

        Assert.True(Draw(Maria, signingOut: true).Find(".dp-btn--out").HasAttribute("disabled"));
    }

    // The person could not be read: whoever it is can still sign out, change the theme and leave.
    [Fact]
    public void WithNobodyRead_TheKeysAndTheSignOutStand_AndNoNameIsAskedFor()
    {
        var cut = Draw(null);

        Assert.Empty(cut.FindAll(".dp-id"));
        cut.Find("form.dp-out").Submit();
        Assert.Equal(1, _signedOut);
        Assert.Equal(2, cut.FindAll("a.dp-btn").Count);
    }

    [Fact]
    public void TheScrim_AndEscape_Close()
    {
        var cut = Draw(Maria);

        cut.Find(".ps-scrim").Click();
        cut.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(2, _closed);
    }
}
