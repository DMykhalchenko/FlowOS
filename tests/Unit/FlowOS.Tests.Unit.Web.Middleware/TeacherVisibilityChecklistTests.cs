// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9982 / D52-V2a — the teacher's checklist, «N з 6»: photo, «Про мене», directions, a contact in «Зв'язок» (a phone or a messenger), classes in the next two weeks, the page address. No map items at all.
// Each «not done» is read beside its «done» on the same profile.
public sealed class TeacherVisibilityChecklistTests
{
    private static PractitionerProfileDto Profile(
        string slug = "hanna-yoga", string[]? gallery = null, string? bio = "Викладаю хатха-йогу", int disciplines = 1, params (string Network, string Url)[] links) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Ганна", slug, "Active",
            [.. Enumerable.Range(0, disciplines).Select(i => new DisciplineDto("hatha-yoga", "Хатха", "Earth"))],
            gallery ?? ["photo-1"], "Київ", bio, new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
            SocialLinks: [.. links.Select(l => new SocialLinkDto(l.Network, l.Url))]);

    [Fact]
    public void ACompleteTeacherIsSixOfSix_WithNoMapItem_AndABareOneHasOnlyThePageAddress()
    {
        var complete = TeacherVisibilityChecklist.For(Profile(links: ("Telegram", "https://t.me/hanna")), upcomingClassesInWindow: 3);
        var bare = TeacherVisibilityChecklist.For(Profile(gallery: [], bio: null, disciplines: 0), upcomingClassesInWindow: 0);

        Assert.Equal((6, 6, true), (complete.DoneCount, complete.Total, complete.IsComplete));
        Assert.DoesNotContain(complete.Items, i => i.Item is VisibilityItem.AddressOnMap or VisibilityItem.GoogleMapsLink or VisibilityItem.Phone or VisibilityItem.Description);
        Assert.Equal(1, bare.DoneCount);
        Assert.True(bare[VisibilityItem.PageAddress].Done);
        Assert.All(bare.Items.Where(i => i.Item != VisibilityItem.PageAddress), i => Assert.False(i.Done, i.Item.ToString()));
    }

    [Fact]
    public void TheContactIsAMessengerOrAPhone_NotAnyLink()
    {
        Assert.True(TeacherVisibilityChecklist.For(Profile(links: ("Telegram", "https://t.me/hanna")), 1)[VisibilityItem.Contact].Done);
        Assert.True(TeacherVisibilityChecklist.For(Profile(links: ("Viber", "viber://chat?number=%2B380501112233")), 1)[VisibilityItem.Contact].Done);
        Assert.False(TeacherVisibilityChecklist.For(Profile(links: ("Instagram", "https://instagram.com/hanna")), 1)[VisibilityItem.Contact].Done);
        Assert.False(TeacherVisibilityChecklist.For(Profile(), 1)[VisibilityItem.Contact].Done);
        Assert.False(TeacherVisibilityChecklist.For(Profile(links: ("Telegram", "  ")), 1)[VisibilityItem.Contact].Done);
    }

    [Fact]
    public void TheWordsPhotoAndDisciplinesEachDecideTheirOwnItem()
    {
        var noPhoto = TeacherVisibilityChecklist.For(Profile(gallery: []), 1);
        var noBio = TeacherVisibilityChecklist.For(Profile(bio: "  "), 1);
        var noDisciplines = TeacherVisibilityChecklist.For(Profile(disciplines: 0), 1);

        Assert.False(noPhoto[VisibilityItem.Photo].Done);
        Assert.True(noPhoto[VisibilityItem.AboutMe].Done);
        Assert.False(noBio[VisibilityItem.AboutMe].Done);
        Assert.True(noBio[VisibilityItem.Photo].Done);
        Assert.False(noDisciplines[VisibilityItem.Disciplines].Done);
        Assert.True(noDisciplines[VisibilityItem.AboutMe].Done);
    }

    [Fact]
    public void TheClassesAreTheCountPassedIn_AndThePageAddressIsNotDoneWhileItIsAPhoneNumber()
    {
        Assert.Equal(24, TeacherVisibilityChecklist.For(Profile(), 24)[VisibilityItem.ClassesInTwoWeeks].Count);
        Assert.False(TeacherVisibilityChecklist.For(Profile(), 0)[VisibilityItem.ClassesInTwoWeeks].Done);

        var phoneSlug = TeacherVisibilityChecklist.For(Profile(slug: "380501112233"), 1)[VisibilityItem.PageAddress];
        Assert.False(phoneSlug.Done);
        Assert.True(phoneSlug.PageAddressIsPhone);
        Assert.True(TeacherVisibilityChecklist.For(Profile(slug: "hanna-yoga"), 1)[VisibilityItem.PageAddress].Done);
    }
}
