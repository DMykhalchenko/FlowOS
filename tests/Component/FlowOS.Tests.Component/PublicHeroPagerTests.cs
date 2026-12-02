using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// #7319 layer 1 — the keyboard and re-use half of the hero's photo pager (the page-level half is in
// PractitionerPublicProfileAuraTests).
public sealed class PublicHeroPagerTests : FlowOSTestContext
{
    private static readonly string[] Trio = ["/media/a", "/media/b", "/media/c"];

    public PublicHeroPagerTests()
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);
    }

    private IRenderedComponent<PublicHero> RenderHero(IReadOnlyList<string> photos) =>
        Render<PublicHero>(p => p
            .Add(c => c.Title, "Teacher")
            .Add(c => c.Photos, photos)
            .Add(c => c.PhotosLabel, "Photos")
            .Add(c => c.PhotoDotLabel, "Photo {0} of {1}"));

    [Fact]
    public void ArrowKeys_MoveBetweenPhotos_AndStopAtTheEnds()
    {
        var cut = RenderHero(Trio);

        cut.FindAll(".pub-hero-dot")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });
        Assert.Equal("/media/a?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.FindAll(".pub-hero-dot")[0].KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal("/media/b?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.FindAll(".pub-hero-dot")[1].KeyDown(new KeyboardEventArgs { Key = "End" });
        Assert.Equal("/media/c?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.FindAll(".pub-hero-dot")[2].KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal("/media/c?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.FindAll(".pub-hero-dot")[2].KeyDown(new KeyboardEventArgs { Key = "Home" });
        Assert.Equal("/media/a?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));
    }

    // Roving tabindex: only the current tab is in the tab order.
    [Fact]
    public void OnlyTheCurrentDot_IsInTheTabOrder()
    {
        var cut = RenderHero(Trio);

        cut.FindAll(".pub-hero-dot")[1].Click();

        Assert.Equal(["-1", "0", "-1"], cut.FindAll(".pub-hero-dot").Select(d => d.GetAttribute("tabindex")));
    }

    // The page component is reused when the route moves to another profile: the new pager starts on its own
    // main photo, not on the previous person's index.
    [Fact]
    public void NewPhotos_StartTheirPagerOnTheFirstPhoto()
    {
        var cut = RenderHero(Trio);
        cut.FindAll(".pub-hero-dot")[2].Click();
        Assert.Equal("/media/c?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));

        cut.Render(p => p.Add(c => c.Photos, ["/media/x", "/media/y"]));

        Assert.Equal("/media/x?variant=medium&r=2", cut.Find(".pub-hero-photo").GetAttribute("src"));
        Assert.Equal("true", cut.FindAll(".pub-hero-dot")[0].GetAttribute("aria-selected"));
    }
}
