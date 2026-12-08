using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8390 — the «Викладачі» sheet over the phone front door (board SpaceTeachers). Each negative carries its control in the
// same test: an "absent" claim must fail for a sheet that simply rendered nothing.
public sealed class StudioTeachersSheetTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private static StudioPublicTeacher Teacher(string name, string? profileSlug = "olena") =>
        new(Guid.NewGuid(), name, null, null, profileSlug);

    private static AvailableSlotDto SlotBy(StudioPublicTeacher teacher) =>
        new(Guid.NewGuid(), "Віньяса", DateTimeOffset.UtcNow.AddDays(3), DateTimeOffset.UtcNow.AddDays(3).AddHours(1), 12, 9,
            teacher.DisplayName, InstructorId: teacher.Id);

    private static StudioPublicHome Home(StudioPublicTeacher[] teachers, AvailableSlotDto[]? slots = null, StudioPublicTeacher[]? renting = null) =>
        new("Demo Studio", Slug, null, "Київ", null, null, slots ?? [], teachers, [], RentingTeachers: renting);

    private IRenderedComponent<StudioTeachersSheet> Render(StudioPublicHome home) =>
        Render<StudioTeachersSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug));

    [Fact]
    public void Row_LeadsToThePublicPage_AndNamesTheNearestClass()
    {
        var teacher = Teacher("Олена Коваль", "olena-koval");
        var cut = Render(Home([teacher], [SlotBy(teacher)]));

        var row = Assert.Single(cut.FindAll("a.stt-row"));
        Assert.Equal("/p/olena-koval", row.GetAttribute("href"));
        Assert.Equal("Олена Коваль", row.QuerySelector(".stt-name")!.TextContent);
        Assert.Contains("Віньяса", row.QuerySelector(".stt-next")!.TextContent);
    }

    [Fact]
    public void TeacherWithoutClasses_SaysSo_AndOneWithClassesDoesNot()
    {
        var busy = Teacher("Зайнята");
        var idle = Teacher("Вільна");
        var cut = Render(Home([busy, idle], [SlotBy(busy)]));

        var next = cut.FindAll(".stt-next").Select(n => n.TextContent).ToArray();
        Assert.Contains("Віньяса", next[0]);
        Assert.DoesNotContain("Віньяса", next[1]);
        Assert.NotEmpty(next[1]);
    }

    // Owner 25.11, D52-X37 — a teacher without a public page is the SAME row, without «›» and not a link; the one with a page is the control.
    [Fact]
    public void TeacherWithoutAPublicPage_IsTheSameRow_WithoutALinkAndWithoutAChevron()
    {
        var cut = Render(Home([Teacher("З сторінкою"), Teacher("Без сторінки", profileSlug: null)]));

        Assert.Equal(["З сторінкою", "Без сторінки"], cut.FindAll(".stt-name").Select(n => n.TextContent));

        var linked = Assert.Single(cut.FindAll("a.stt-row"));
        Assert.Equal("/p/olena", linked.GetAttribute("href"));
        Assert.NotNull(linked.QuerySelector(".stt-chev"));

        var plain = Assert.Single(cut.FindAll("span.stt-row--plain"));
        Assert.Equal("Без сторінки", plain.QuerySelector(".stt-name")!.TextContent);
        Assert.Null(plain.QuerySelector(".stt-chev"));
        Assert.NotEmpty(plain.QuerySelector(".stt-next")!.TextContent);
    }

    // D52-X74 — 48px in the phone sheet, photo or initials; the 1440 tab keeps its board's 40px.
    [Theory]
    [InlineData(false, 48)]
    [InlineData(true, 40)]
    public void Avatars_HaveTheSizeOfTheirBoard_WithAPhotoAndWithout(bool desk, int size)
    {
        var home = Home([Teacher("З фото") with { AvatarUrl = "/media/a.webp" }, Teacher("Без фото")]);

        var cut = Render<StudioTeacherRows>(p => p.Add(c => c.Home, home).Add(c => c.Desk, desk));

        Assert.Equal([size, size], cut.FindComponents<TeacherAvatar>().Select(a => a.Instance.Size));
    }

    [Fact]
    public void RentingTeachers_AreListedAfterTheStudiosOwn()
    {
        var cut = Render(Home([Teacher("Своя")], renting: [Teacher("Орендар", "orendar")]));

        Assert.Equal(["Своя", "Орендар"], cut.FindAll(".stt-name").Select(n => n.TextContent));
    }

    // D52-X6, D52-X37 — every teacher is one list: no «Ще N» and no second list behind a link at its foot, however many there are.
    [Fact]
    public void EveryTeacher_IsListed_AndNothingActsAtTheFootOfTheList()
    {
        StudioPublicTeacher[] six = [.. Enumerable.Range(1, 5).Select(i => Teacher($"Викладач {i}", $"t{i}")), Teacher("Шостий", profileSlug: null)];

        var cut = Render(Home(six));

        Assert.Equal(6, cut.FindAll(".stt-row").Count);
        Assert.Empty(cut.FindAll("a[href*='all=1']"));
        Assert.Equal("Шостий", cut.FindAll(".stt-name")[^1].TextContent);
    }

    [Fact]
    public void ThePhoneRow_IsNotTheDeskOne()
    {
        var cut = Render(Home([Teacher("А", "a")]));

        Assert.DoesNotContain("stt-list--desk", cut.Find(".stt-list").ClassList);
    }

    [Fact]
    public void Frame_IsTitledByTheSection_AndClosesBackToThePage()
    {
        var cut = Render(Home([Teacher("А")]));

        Assert.Contains("shs--short", cut.Find(".shs").ClassList);
        Assert.Equal($"/s/{Slug}", cut.Find("a.shs-scrim").GetAttribute("href"));
        Assert.NotEmpty(cut.Find(".shs-title").TextContent);
    }
}
