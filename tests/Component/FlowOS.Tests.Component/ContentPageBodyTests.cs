// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Presentation;
using FlowOS.Web.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14059 (board ContentPage) — a page a teacher or a space wrote, as the app draws it.
public sealed class ContentPageBodyTests : FlowOSTestContext
{
    private const string Site = "https://flowos.test";

    private static readonly ContentPageAddress About = new(OfTeacher: true, "olena", "about");

    private readonly IContentPageReader _pages = Substitute.For<IContentPageReader>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private int _toAuthor;
    private int _left;

    public ContentPageBodyTests()
    {
        var origin = Substitute.For<IPublicOrigin>();
        origin.Origin(Arg.Any<string>()).Returns(Site);
        Services.AddSingleton(origin);
        Services.AddSingleton(_pages);
    }

    private static WrittenPage Written(string title, params ContentBlockDto[] blocks) =>
        new(new PublicContentPageDto("about", title, blocks, title, "", null, null, null), "Olena");

    private static ContentBlockDto Block(int order, string type, string? label = null, string? url = null, string? image = null, IReadOnlyList<GalleryItemDto>? gallery = null) =>
        new(Guid.NewGuid(), order, type, null, null, null, label, url, null, null, null, image, null, null, gallery);

    private IRenderedComponent<ContentPageBody> Draw(ContentPageAddress address, Func<Exception, bool>? failure = null) => Render<ContentPageBody>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.Address, address).Add(x => x.MediaHost, Site).Add(x => x.OnFailure, failure)
        .Add(x => x.OnAuthor, EventCallback.Factory.Create(this, () => _toAuthor++)).Add(x => x.OnLeave, EventCallback.Factory.Create(this, () => _left++)));

    [Theory]
    [InlineData(true, "/p/olena", "https://flowos.test/p/olena/pages/about")]
    [InlineData(false, "/s/olena", "https://flowos.test/pages/olena/about")]
    public async Task TheArticle_HasThePicturesOfTheSite_LeadsToItsAuthor_AndSharesTheAddressOfTheSite(bool ofTeacher, string author, string shared)
    {
        var address = About with { OfTeacher = ofTeacher };
        var share = JSInterop.SetupModule(i => i.Arguments is [string path, ..] && path.Contains("share", StringComparison.Ordinal));
        var copied = share.Setup<string>("shareOrCopy", _ => true);
        copied.SetResult("shared");
        _pages.ReadAsync(address, _actor, Arg.Any<CancellationToken>()).Returns(Written(
            "About", Block(1, "Image", image: "one.webp"), Block(2, "Gallery", gallery: [new("two.webp", "Hall", null)]), Block(3, "Cta", "Classes", "/s/olena/classes")));

        var cut = Draw(address);

        Assert.Equal([Site + "/media/one.webp", Site + "/media/two.webp"], cut.FindAll("img").Select(i => i.GetAttribute("src")));
        Assert.Equal("/s/olena/classes", cut.Find(".pub-content-closing-key").GetAttribute("href"));
        Assert.Equal(("‹ Olena", author), (cut.Find(".pub-content-back").TextContent, cut.Find(".pub-content-back").GetAttribute("href")));
        await cut.Find(".pub-content-back").ClickAsync(new());
        Assert.Equal((1, 0), (_toAuthor, _left));

        await cut.Find(".pub-content-share").ClickAsync(new());
        Assert.Equal(shared, Assert.Single(copied.Invocations).Arguments[0]);
    }

    // What an author types reaches the app with no policy of the site behind it: an address that runs instead of leading somewhere is not drawn, as a key in the text or at the foot.
    [Theory]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(" JavaScript:alert(1)", false)]
    [InlineData("java\nscript:alert(1)", false)]
    [InlineData("data:text/html,<b>x</b>", false)]
    [InlineData("intent://x#Intent;end", false)]
    [InlineData("/classes?from=10:00", true)]
    [InlineData("classes", true)]
    [InlineData("https://flowos.test/a", true)]
    [InlineData("tel:+380000000000", true)]
    public void AKey_IsDrawn_OnlyWhenItLeadsSomewhere(string url, bool drawn)
    {
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(Written("About", Block(1, "Cta", "First", url), Block(2, "RichText"), Block(3, "Cta", "Last", url)));

        var cut = Draw(About);

        Assert.Equal((drawn ? 1 : 0, drawn ? 1 : 0), (cut.FindAll(".pub-cta").Count, cut.FindAll(".pub-content-closing-key").Count));
        Assert.Equal("About", cut.Find("h1").TextContent);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ", false)]
    [InlineData("https://vimeo.com/76979871", "https://player.vimeo.com/video/76979871", false)]
    [InlineData("https://example.com/", null, true)]
    [InlineData("http://example.com/", null, true)]
    [InlineData("javascript:alert(1)", null, false)]
    [InlineData("/p/olena", null, false)]
    [InlineData("https://0.0.0.1/", null, false)]
    [InlineData("https://localhost/", null, false)]
    public void AVideo_IsShownInThePage_AndAnotherAddressIsALink_OnTheSiteAndInTheApp(string url, string? player, bool link)
    {
        var page = Written("About", Block(1, "Embed") with { EmbedUrl = url });
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(page);

        foreach (var find in new Func<string, IReadOnlyList<AngleSharp.Dom.IElement>>[] { Draw(About).FindAll, Render<ContentPageView>(p => p.Add(x => x.Page, page.Page).Add(x => x.CanonicalUrl, Site)).FindAll })
        {
            Assert.Equal(player is null ? [] : [player], find("iframe").Select(f => f.GetAttribute("src")));
            Assert.Equal(link ? [url] : [], find(".pub-content-richtext a").Select(a => a.GetAttribute("href")));
        }
    }

    [Fact]
    public async Task NoPage_SaysSo_AndLeadsBack()
    {
        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs((WrittenPage?)null);
        var cut = Draw(About);

        Assert.Single(cut.FindAll(".cpb-absent"));
        Assert.Empty(cut.FindAll("[role=alert]"));
        await cut.Find(".cpb-back").ClickAsync(new());
        Assert.Equal((0, 1), (_toAuthor, _left));
    }

    [Fact]
    public async Task AFailedRead_IsNotAMissingPage_AndTheRetryShowsThePage()
    {
        _pages.ReadAsync(default!, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("offline"));
        var cut = Draw(About);
        Assert.Empty(cut.FindAll(".cpb-absent"));

        _pages.ReadAsync(default!, default, default).ReturnsForAnyArgs(Written("About"));
        await cut.Find("[role=alert] button").ClickAsync(new());

        cut.WaitForAssertion(() => Assert.Equal("About", cut.Find("h1").TextContent));
    }

    [Fact]
    public void AnEndedSession_IsTheHostsToAnswer()
    {
        var ended = new InvalidOperationException("ended");
        Exception? told = null;
        _pages.ReadAsync(default!, default, default).ThrowsAsyncForAnyArgs(ended);

        var cut = Draw(About, e => { told = e; return true; });

        Assert.Same(ended, told);
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task ALinkToAnotherPage_ShowsThatPage_AndALateAnswerOfTheFirstChangesNothing()
    {
        var first = new TaskCompletionSource<WrittenPage?>();
        var other = About with { Page = "rules" };
        _pages.ReadAsync(About, _actor, Arg.Any<CancellationToken>()).Returns(first.Task);
        _pages.ReadAsync(other, _actor, Arg.Any<CancellationToken>()).Returns(Written("Rules"));
        var cut = Draw(About);

        cut.Render(p => p.Add(x => x.Address, other));
        await cut.InvokeAsync(() => first.SetResult(Written("About")));

        Assert.Equal("Rules", cut.Find("h1").TextContent);
    }
}
