using FlowOS.Web.Components.Pages;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 — the three role screens of the landing follow boards Landing{Teacher,Space,Student} / LandingPhone* (D35 W20-02…04,
// owner 2026-10-24): a promise, a paragraph, «Що відкривається» as six blocks (seven for the teacher since #11809), one action and a product screen in a phone.
// The comparison «Як зараз → Як з FlowOS» and the role captions «знання / гостинність / допитливість» are off the boards.
public sealed class HomeRoleScreensTests : FlowOSTestContext
{
    private const string TeachHref = "/account/sign-in?intent=teach";
    private const string HostHref = "/account/sign-in?intent=host";
    private const string LearnHref = "/practitioners?intent=learn";

    private static readonly string[] Roles = ["teacher", "space", "student"];

    [Fact]
    public void EachRoleScreen_IsTheOnlyTargetOfItsHeroRow_InTheHeroOrder()
    {
        var cut = Render<Home>();

        var rows = cut.FindAll(".lp-hero-role").Select(a => a.GetAttribute("href")).ToArray();
        Assert.Equal(Roles.Select(r => $"#lp-role-{r}"), rows);
        foreach (var role in Roles)
        {
            var target = Assert.Single(cut.FindAll($"#lp-role-{role}"));
            Assert.Equal("section", target.LocalName);
            Assert.Contains("lrs", target.ClassList);
        }

        var order = cut.FindAll("section.lrs").Select(s => s.Id);
        Assert.Equal(Roles.Select(r => $"lp-role-{r}"), order);
    }

    [Fact]
    public void EachRoleScreen_HasItsBlocks_WithAGlyphAndATitleAndAText_AndNoKeyShowsThrough()
    {
        var cut = Render<Home>();

        foreach (var role in Roles)
        {
            var screen = cut.Find($"#lp-role-{role}");
            var blocks = screen.QuerySelectorAll(".lrs-block");

            Assert.Equal(role == "teacher" ? 7 : 6, blocks.Length);
            Assert.All(blocks, b =>
            {
                Assert.NotNull(b.QuerySelector(".lrs-glyph svg"));
                Assert.False(string.IsNullOrWhiteSpace(b.QuerySelector(".lrs-block-title")!.TextContent));
                Assert.False(string.IsNullOrWhiteSpace(b.QuerySelector(".lrs-block-text")!.TextContent));
            });
            Assert.Equal("What opens up", screen.QuerySelector(".lrs-head")!.TextContent);
            Assert.DoesNotContain("Home.", screen.TextContent);
        }
    }

    // «· незабаром» is on the two rows of hourly hall rental, at every width, and nowhere else (owner 2026-10-24: the phone too;
    // conditions and the alarm are built — the «Умови» sheet works). The control: the mark is in the markup of both rows, so an
    // "only there" claim cannot be satisfied by a screen that drew no marks at all.
    [Fact]
    public void TheSoonMark_IsOnTheHourlyRentalRowsOnly_AndIsNeverHiddenByWidth()
    {
        var cut = Render<Home>();

        int[] MarkedRows(string role) => cut.FindAll($"#lp-role-{role} .lrs-block")
            .Select((b, i) => (b, i: i + 1)).Where(x => x.b.QuerySelector(".lrs-soon-mark") is not null).Select(x => x.i).ToArray();

        Assert.Equal([4], MarkedRows("teacher"));
        Assert.Equal([2], MarkedRows("space"));
        Assert.Empty(MarkedRows("student"));
        Assert.All(cut.FindAll(".lrs-soon-mark"), m =>
        {
            Assert.Contains("soon", m.TextContent);
            Assert.DoesNotContain("lrs-t-desk", m.ClassList);
        });
    }

    [Fact]
    public void TheComparisonAndTheRoleCaptions_AreGone()
    {
        var cut = Render<Home>();

        Assert.Empty(cut.FindAll(".lrs-now"));
        Assert.Empty(cut.FindAll(".lrs-now-row"));
        Assert.Empty(cut.FindAll(".lp-hero-role-essence"));
        Assert.Empty(cut.FindAll(".lp-b3"));
        Assert.All(cut.FindAll(".lp-hero-role"), r =>
        {
            Assert.NotNull(r.QuerySelector(".lp-hero-role-name"));
            Assert.NotNull(r.QuerySelector(".lp-hero-role-sub"));
            Assert.NotNull(r.QuerySelector(".lp-hero-role-go"));
        });
    }

    [Fact]
    public void EachAction_LeadsToItsRolesDoor_AndTheProductScreenIsDecorative()
    {
        var cut = Render<Home>();

        Assert.Equal(TeachHref, cut.Find("#lp-role-teacher .lrs-action a").GetAttribute("href"));
        Assert.Equal(HostHref, cut.Find("#lp-role-space .lrs-action a").GetAttribute("href"));
        Assert.Equal(LearnHref, cut.Find("#lp-role-student .lrs-action a").GetAttribute("href"));
        foreach (var role in Roles)
        {
            var phone = cut.Find($"#lp-role-{role} .lrs-screen");
            Assert.Equal("true", phone.GetAttribute("aria-hidden"));
            Assert.Equal(4, phone.QuerySelectorAll(".lp-phone-row").Length);
        }
    }

    [Fact]
    public void TheSpacePhone_MarksAFullClassInTheDangerInk_AndTheOthersNot()
    {
        var cut = Render<Home>();

        var meta = cut.FindAll("#lp-role-space .lp-phone-meta");

        Assert.Contains("lp-phone-meta-full", meta[3].ClassList);
        Assert.DoesNotContain(meta.Take(3), m => m.ClassList.Contains("lp-phone-meta-full"));
    }
}
