using FlowOS.Web.Components;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// #9759 — «Актуальне» drew «Знайти» twice: the page's key (→ /practitioners) and the empty-cell assist's card (→ /discover, which only redirects to the catalogue). A key is a destination, not a spelling.
public sealed class DockPageActionTargetsTests
{
    private static DockPageAction Find(string href) => new("Знайти", "compass", Href: href, HeadLabel: "Знайти");

    [Theory]
    [InlineData("/discover", "/practitioners")]
    [InlineData("/practitioners", "/practitioners")]
    [InlineData("/practitioner/find-space", "/practitioner/find-space")]
    [InlineData(null, null)]
    public void TheCatalogueHasOneAddress_AndEveryOtherAddressIsItself(string? href, string? expected) =>
        Assert.Equal(expected, DockPageActionTargets.Canonical(href));

    [Theory]
    [InlineData("/discover")]
    [InlineData("/practitioners")]
    public void AnAssistKeyToTheCatalogue_IsNotAddedWhenThePageAlreadyHasOne_UnderEitherAddress(string assistHref)
    {
        var page = new List<DockPageAction> { Find(DockPageActionTargets.Catalogue) };
        var other = new DockPageAction("Змінити напрями", "settings", Href: "/me/settings?active=disciplines");

        var merged = DockPageActionTargets.WithAssist(page, [Find(assistHref), other]);

        // The control: the repeat is gone AND the assist action with its own destination survived — a merge that dropped everything would pass the first half alone.
        Assert.Single(merged, a => DockPageActionTargets.Canonical(a.Href) == DockPageActionTargets.Catalogue);
        Assert.Contains(other, merged);
        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void TwoAssistKeysToOneDestination_AreOneKey_AndTheFirstStays()
    {
        var first = Find("/discover");
        var second = Find("/practitioners");

        var merged = DockPageActionTargets.WithAssist([], [first, second]);

        Assert.Same(first, Assert.Single(merged));
    }

    [Fact]
    public void AnActionThatRunsAHandler_HasNoAddress_AndIsNeverARepeat()
    {
        var run = new DockPageAction("Відкрити", "trust", OnClick: EventCallback.Factory.Create(this, () => { }));
        var again = new DockPageAction("Відкрити", "trust", OnClick: EventCallback.Factory.Create(this, () => { }));

        var merged = DockPageActionTargets.WithAssist([run], [again]);

        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void ThePageKeysKeepTheirOrder_AndTheAssistKeysFollow()
    {
        var create = new DockPageAction("Заняття", "plus", Create: true, Href: "/admin/schedule/new");
        var find = Find(DockPageActionTargets.Catalogue);
        var widen = new DockPageAction("Змінити напрями", "settings", Href: "/me/settings?active=disciplines");

        var merged = DockPageActionTargets.WithAssist([create, find], [Find("/discover"), widen]);

        Assert.Equal([create, find, widen], merged);
    }
}
