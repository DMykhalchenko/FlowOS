// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10314 — the rule itself: a profile needs both a bio of at least 100 characters (spaces around it do not count) and a class in the window.
public sealed class PublicPageIndexingTests
{
    [Theory]
    [InlineData(PublicPageIndexing.MinBioLength, true, true)]
    [InlineData(PublicPageIndexing.MinBioLength - 1, true, false)]
    [InlineData(PublicPageIndexing.MinBioLength, false, false)]
    [InlineData(0, true, false)]
    public void IsPractitionerIndexable_NeedsABioAndAClass(int bioLength, bool hasClass, bool expected) =>
        Assert.Equal(expected, PublicPageIndexing.IsPractitionerIndexable(new string('а', bioLength), hasClass));

    [Fact]
    public void IsPractitionerIndexable_CountsTheBioWithoutSurroundingSpaces() =>
        Assert.False(PublicPageIndexing.IsPractitionerIndexable("  " + new string('а', PublicPageIndexing.MinBioLength - 1) + "  ", hasClass: true));

    [Fact]
    public void IsPractitionerIndexable_NoBioIsThin() =>
        Assert.False(PublicPageIndexing.IsPractitionerIndexable(null, hasClass: true));

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void IsStudioIndexable_FollowsTheClass(bool hasClass, bool expected) =>
        Assert.Equal(expected, PublicPageIndexing.IsStudioIndexable(hasClass));
}
