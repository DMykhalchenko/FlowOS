// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #14125 — the page a found row opens in the app.
public sealed class FoundRowHrefTests
{
    private static readonly Guid s_id = Guid.Parse("6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b");

    [Theory]
    [InlineData(FeedGroupPolicy.ActualId, null, FeedItemKind.Schedule, null, false, "/me/event/{0}")]
    [InlineData(FeedGroupPolicy.ActualId, null, FeedItemKind.Trust, null, true, "/me/close/{0}")]
    [InlineData(FeedGroupPolicy.FavoritesId, null, FeedItemKind.Schedule, null, true, "/me/event/{0}")]
    [InlineData(FeedGroupPolicy.FavoritesId, null, FeedItemKind.Schedule, "olena-koval", false, "/p/olena-koval")]
    [InlineData(FeedGroupPolicy.EnrollmentsId, null, FeedItemKind.Enrollment, null, false, "/me/feed?group=enrollments&item={0}")]
    public void ARowOfTheStudent_HasItsPage(string group, string? view, FeedItemKind kind, string? person, bool teachesOrHosts, string expected) =>
        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture, expected, s_id), HrefOf(group, view, kind, person, teachesOrHosts));

    [Theory]
    [InlineData(FeedGroupPolicy.ActualId, null, FeedItemKind.Schedule, null, true)]
    [InlineData(FeedGroupPolicy.ActualId, null, FeedItemKind.Payment, null, false)]
    [InlineData(FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ViewInterest, FeedItemKind.Other, null, false)]
    [InlineData(FeedGroupPolicy.FavoritesId, null, FeedItemKind.Schedule, "", false)]
    [InlineData(FeedGroupPolicy.ClientsId, null, FeedItemKind.Student, null, true)]
    public void AnyOtherRow_IsWorkedWithInItsCell(string group, string? view, FeedItemKind kind, string? person, bool teachesOrHosts) =>
        Assert.Null(HrefOf(group, view, kind, person, teachesOrHosts));

    private static string? HrefOf(string group, string? view, FeedItemKind kind, string? person, bool teachesOrHosts)
    {
        var row = Substitute.For<IEventFeedItem>();
        row.Id.Returns(s_id);
        row.Kind.Returns(kind);
        row.PersonSlug.Returns(person);
        return FoundRowHref.Of(new CrossFeedHit(group, "label", 1, [row], view), row, teachesOrHosts);
    }
}
