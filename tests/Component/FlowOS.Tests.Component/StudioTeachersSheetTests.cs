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

    private IRenderedComponent<StudioTeachersSheet> Render(StudioPublicHome home, bool all = false) =>
        Render<StudioTeachersSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug).Add(c => c.All, all));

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

    [Fact]
    public void TeacherWithoutAPublicPage_IsNotListed()
    {
        var cut = Render(Home([Teacher("З сторінкою"), Teacher("Без сторінки", profileSlug: null)]));

        Assert.Equal(["З сторінкою"], cut.FindAll(".stt-name").Select(n => n.TextContent));
    }

    [Fact]
    public void RentingTeachers_AreListedAfterTheStudiosOwn()
    {
        var cut = Render(Home([Teacher("Своя")], renting: [Teacher("Орендар", "orendar")]));

        Assert.Equal(["Своя", "Орендар"], cut.FindAll(".stt-name").Select(n => n.TextContent));
    }

    [Fact]
    public void MoreThanThree_ShowThree_AndALinkToTheFullList_WhichShowsAll()
    {
        StudioPublicTeacher[] five = [.. Enumerable.Range(1, 5).Select(i => Teacher($"Викладач {i}", $"t{i}"))];

        var collapsed = Render(Home(five));
        Assert.Equal(3, collapsed.FindAll(".stt-row").Count);
        Assert.Equal($"/s/{Slug}?sheet=teachers&all=1", collapsed.Find("a.stt-more").GetAttribute("href"));
        Assert.Contains("2", collapsed.Find("a.stt-more").TextContent);

        var full = Render(Home(five), all: true);
        Assert.Equal(5, full.FindAll(".stt-row").Count);
        Assert.Empty(full.FindAll("a.stt-more"));
    }

    [Fact]
    public void ThreeOrFewer_HaveNoMoreLink()
    {
        var cut = Render(Home([Teacher("А", "a"), Teacher("Б", "b"), Teacher("В", "v")]));

        Assert.Equal(3, cut.FindAll(".stt-row").Count);
        Assert.Empty(cut.FindAll("a.stt-more"));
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
