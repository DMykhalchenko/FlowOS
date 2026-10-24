using FlowOS.Web.Components.Pages;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 — the teacher's screen of the landing follows boards LandingTeacher / LandingPhoneTeacher (D35 W20-02,
// W20-08). Two board lines are deliberately not drawn as the phone board has them: «поруч» and «точка на мапі»
// (D35-C2 — no map and no «near» for the student) and «Зал на годину» without the mark (D35-C6 — hall rental is
// priced per class, so the by-the-hour promise is «незабаром» at every width).
public sealed class HomeTeacherScreenTests : FlowOSTestContext
{
    private const string TeachHref = "/account/sign-in?mode=register&intent=teach";

    [Fact]
    public void TeacherScreen_IsTheOnlyTargetOfTheHeroTeacherRow()
    {
        var cut = Render<Home>();

        var target = Assert.Single(cut.FindAll("#lp-role-teacher"));

        Assert.Equal("section", target.LocalName);
        Assert.Contains("lrs", target.ClassList);
        Assert.Equal("#lp-role-teacher", cut.Find(".lp-hero-role").GetAttribute("href"));
    }

    [Fact]
    public void TeacherScreen_HasFivePainLines_AndFiveAnswers_AndTheSmallerPhoneShowsThreeAndFour()
    {
        var cut = Render<Home>();

        var now = cut.FindAll("#lp-role-teacher .lrs-now-row");
        var answers = cut.FindAll("#lp-role-teacher .lrs-answer");

        Assert.Equal(5, now.Count);
        Assert.Equal(5, answers.Count);
        Assert.Equal(2, now.Count(r => r.ClassList.Contains("lrs-row-desk")));
        Assert.Equal(1, answers.Count(r => r.ClassList.Contains("lrs-row-desk")));
    }

    [Fact]
    public void TeacherScreen_MarksTheHallByTheHour_AndTheStandIn_AsSoon()
    {
        var cut = Render<Home>();

        var answers = cut.FindAll("#lp-role-teacher .lrs-answer");

        Assert.Equal([false, true, false, false, true], answers.Select(a => a.ClassList.Contains("lrs-soon")));
        Assert.All(answers.Where(a => a.ClassList.Contains("lrs-soon")), a => Assert.NotNull(a.QuerySelector(".lrs-soon-mark")));
    }

    // Owner 2026-10-24: «незабаром» is on the desktop board (LandingTeacher) and NOT on the phone board (LandingPhoneTeacher), so
    // the mark is a desktop-only span, like the longer wording. The phone wording stays D35-C2's until the owner answers.
    [Fact]
    public void TeacherScreen_TheSoonMark_IsDesktopOnly()
    {
        var cut = Render<Home>();

        var marks = cut.FindAll("#lp-role-teacher .lrs-soon-mark");
        Assert.Equal(2, marks.Count);
        Assert.All(marks, m => Assert.Contains("lrs-t-desk", m.ClassList));

        // The control: the mark is still in the markup for the desktop, on exactly the two rows the desktop board marks.
        Assert.Equal([1, 4], cut.FindAll("#lp-role-teacher .lrs-answer").Select((a, i) => (a, i)).Where(x => x.a.QuerySelector(".lrs-soon-mark") is not null).Select(x => x.i));
    }

    [Fact]
    public void TeacherScreen_EveryAnswerCarriesAGlyph_AndNoResourceKeyShowsThrough()
    {
        var cut = Render<Home>();

        var screen = cut.Find("#lp-role-teacher");

        Assert.All(screen.QuerySelectorAll(".lrs-answer"), a => Assert.NotNull(a.QuerySelector(".lrs-glyph svg")));
        Assert.DoesNotContain("Home.", screen.TextContent);
    }

    [Fact]
    public void TeacherScreen_DoesNotPromiseAMapOrAPlaceNearby()
    {
        var cut = Render<Home>();

        var text = cut.Find("#lp-role-teacher").TextContent.ToLowerInvariant();

        Assert.DoesNotContain("map", text);
        Assert.DoesNotContain("мап", text);
        Assert.DoesNotContain("поруч", text);
        Assert.DoesNotContain("nearby", text);
    }

    [Fact]
    public void TeacherScreen_ActionLeadsToTeacherRegistration_AndTheProductScreenIsDecorative()
    {
        var cut = Render<Home>();

        var action = cut.Find("#lp-role-teacher .lrs-action a");
        var phone = cut.Find("#lp-role-teacher .lrs-screen");

        Assert.Equal(TeachHref, action.GetAttribute("href"));
        Assert.Equal("true", phone.GetAttribute("aria-hidden"));
        Assert.Equal(4, phone.QuerySelectorAll(".lp-phone-row").Length);
    }
}
