// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Profile;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10630 / D52-P11, D52-P11b — the student's checklist, «N з 5»: photo, name and surname, phone, e-mail, «Що цікавить»; favourites is a sixth, optional item outside the count.
public sealed class StudentProfileChecklistTests
{
    private static StudentProfileFacts Full() => new(HasPhoto: true, DisplayName: "Марія Бондар", Phone: "+380501112233", Email: "maria@example.com", Interests: 2, FollowsAnyone: true);

    [Fact]
    public void AFullProfileIsFiveOfFive_AndABareOneIsZero()
    {
        var full = StudentProfileChecklist.For(Full());
        var bare = StudentProfileChecklist.For(new StudentProfileFacts(false, null, null, null, 0, false));

        Assert.Equal((5, 5, true), (full.DoneCount, full.Total, full.IsComplete));
        Assert.Equal((0, 5, false), (bare.DoneCount, bare.Total, bare.IsComplete));
        Assert.Equal(
            [StudentProfileItem.Photo, StudentProfileItem.FullName, StudentProfileItem.Phone, StudentProfileItem.Email, StudentProfileItem.Interests, StudentProfileItem.Favourites],
            full.Items.Select(i => i.Item).ToArray());
    }

    [Fact]
    public void Favourites_IsOptional_NeverCountedAndNeverKeepsTheProfileIncomplete()
    {
        var withoutFavourites = StudentProfileChecklist.For(Full() with { FollowsAnyone = false });

        Assert.True(withoutFavourites.IsComplete);
        Assert.Equal(5, withoutFavourites.Total);
        Assert.True(withoutFavourites[StudentProfileItem.Favourites].Optional);
        Assert.False(withoutFavourites[StudentProfileItem.Favourites].Done);
        Assert.True(StudentProfileChecklist.For(Full())[StudentProfileItem.Favourites].Done);
    }

    [Theory]
    [InlineData("Марія Бондар", true)]
    [InlineData("  Марія   Бондар  ", true)]
    [InlineData("Марія", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void FullName_IsDoneOnlyForANameAndASurname(string? displayName, bool done) =>
        Assert.Equal(done, StudentProfileChecklist.For(Full() with { DisplayName = displayName })[StudentProfileItem.FullName].Done);

    [Fact]
    public void EachItemIsReadFromItsOwnFact()
    {
        Assert.False(StudentProfileChecklist.For(Full() with { HasPhoto = false })[StudentProfileItem.Photo].Done);
        Assert.False(StudentProfileChecklist.For(Full() with { Phone = " " })[StudentProfileItem.Phone].Done);
        Assert.False(StudentProfileChecklist.For(Full() with { Email = null })[StudentProfileItem.Email].Done);
        Assert.False(StudentProfileChecklist.For(Full() with { Interests = 0 })[StudentProfileItem.Interests].Done);
        Assert.Equal(4, StudentProfileChecklist.For(Full() with { Email = null }).DoneCount);
    }

    [Fact]
    public void EachItemOpensThePlaceWhereItIsFixed()
    {
        Assert.Equal("/settings?active=profile", StudentProfileChecklist.FixHref(StudentProfileItem.Photo));
        Assert.Equal("/settings?active=profile", StudentProfileChecklist.FixHref(StudentProfileItem.FullName));
        Assert.Equal("/settings?active=security", StudentProfileChecklist.FixHref(StudentProfileItem.Phone));
        Assert.Equal("/settings?active=security", StudentProfileChecklist.FixHref(StudentProfileItem.Email));
        Assert.Equal("/settings?active=disciplines", StudentProfileChecklist.FixHref(StudentProfileItem.Interests));
        Assert.Equal("/practitioners", StudentProfileChecklist.FixHref(StudentProfileItem.Favourites));
    }
}
