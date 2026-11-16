using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #10476 — the role screens of the landing took the words of the boards of 14.11, each with the production flag of its function: until the flag is on the
// page keeps the words of before. The hourly hall is «незабаром» until the search for a free hall is on, the Meet line waits for the Meet link, the
// catalogue line for the catalogue; the student's lines carry no flag and read as the board from the start.
public sealed class LandingRoleBlocksFlagsTests : FlowOSTestContext
{
    private readonly Gate _gate = new();

    public LandingRoleBlocksFlagsTests() => Services.AddSingleton<IReleaseFlagGate>(_gate);

    private sealed class Gate : IReleaseFlagGate
    {
        public ReleaseFlag[] On { get; set; } = [];

        public bool IsEnabled(ReleaseFlag flag) => On.Contains(flag);
    }

    private string Localized(string key) => Services.GetRequiredService<IStringLocalizer<PublicResource>>()[key].Value;

    private string Text(IRenderedComponent<Home> cut) => cut.Markup;

    [Fact]
    public void WithNoFlagOn_TheHourlyHallIsSoon_AndTheMeetAndCatalogueLinesAreTheOnesOfBefore()
    {
        var cut = Render<Home>();

        Assert.Contains(Localized("Home.TeacherBlock4TextBefore"), Text(cut));
        Assert.DoesNotContain(Localized("Home.TeacherBlock4Text"), Text(cut));
        Assert.Contains(Localized("Home.SpaceBlock6TextBefore"), Text(cut));
        Assert.DoesNotContain(Localized("Home.SpaceBlock6Text"), Text(cut));
        Assert.Equal(2, cut.FindAll("#lp-role-teacher .lrs-soon, #lp-role-space .lrs-soon, #lp-role-teacher [class*='soon'], #lp-role-space [class*='soon']").Count);
    }

    [Fact]
    public void WithTheFlagsOn_TheBoardsWordsShow_AndTheHourlyHallIsNoLongerSoon()
    {
        _gate.On = [ReleaseFlags.LeasingFindHall, ReleaseFlags.IntegrationsGoogleMeetLink, ReleaseFlags.ClassesCatalogue];

        var cut = Render<Home>();

        Assert.Contains(Localized("Home.TeacherBlock4Text"), Text(cut));
        Assert.Contains(Localized("Home.SpaceBlock6Text"), Text(cut));
        Assert.Empty(cut.FindAll("#lp-role-teacher [class*='soon'], #lp-role-space [class*='soon']"));
    }

    [Fact]
    public void TheStudentLines_AreTheBoards_WithNoFlagOn()
    {
        var cut = Render<Home>();

        Assert.Contains(Localized("Home.StudentBlock3Text"), Text(cut));
        Assert.Contains(Localized("Home.StudentBlock4Text"), Text(cut));
    }
}
