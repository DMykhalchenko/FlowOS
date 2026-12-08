// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63y (2) (#12375) — each «Шукаю» link of the landing screens comes out with the flag of its kind, on the screen the board draws it on.
public sealed class LandingSeekLinksTests : FlowOSTestContext
{
    private string Seek(string key) => Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[key].Value;

    private IRenderedComponent<Home> RenderWith(params ReleaseFlag[] on)
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(on));
        return Render<Home>();
    }

    private static string[] Links(IRenderedComponent<Home> cut, string screen) =>
        [.. cut.FindAll($"#lp-role-{screen} a.lrs-link").Select(a => Uri.UnescapeDataString(a.GetAttribute("href")!))];

    [Fact]
    public void WithNoFlagOn_NoSeekLineIsOnAnyScreen()
    {
        var cut = RenderWith();

        Assert.Equal(3, cut.FindAll("#lp-role-student, #lp-role-teacher, #lp-role-space").Count);
        Assert.Empty(cut.FindAll("a.lrs-link"));
        Assert.DoesNotContain(Seek("Home.Seek.StudentTitle"), cut.Markup);
        Assert.DoesNotContain(Seek("Home.Seek.TeacherHall"), cut.Markup);
    }

    [Fact]
    public void TheClassFlag_AddsTheStudentsRequestAndTheTeachersDemand_EachInItsOwnPlace()
    {
        var cut = RenderWith(ReleaseFlags.RelationshipsSeek);

        Assert.Equal(["/шукаю"], Links(cut, "student"));
        Assert.Equal(["/попит"], Links(cut, "teacher"));
        Assert.Empty(Links(cut, "space"));
        Assert.Contains(Seek("Home.Seek.StudentTitle"), cut.FindAll("#lp-role-student .lrs-block")[1].TextContent);
        Assert.Contains($"{Seek("Home.Seek.StudentText")} {Seek("Home.Seek.StudentLink")}", cut.Find("#lp-role-student a.lrs-link").ParentElement!.TextContent);
        Assert.Contains(Seek("Home.Seek.DemandTitle"), cut.FindAll("#lp-role-teacher .lrs-block")[4].TextContent);
    }

    [Fact]
    public void TheHallFlag_LinksTheSpaceToTheHallRequests_AndAddsTheTeachersSentenceWithoutALink()
    {
        var cut = RenderWith(ReleaseFlags.LeasingSeekHall, ReleaseFlags.LeasingFindHall);

        Assert.Equal(["/шукають-зал"], Links(cut, "space"));
        Assert.Empty(Links(cut, "teacher"));
        Assert.Contains(Seek("Home.Seek.SpaceHall"), cut.FindAll("#lp-role-space .lrs-block")[1].TextContent);
        Assert.Contains(Seek("Home.Seek.TeacherHall"), cut.FindAll("#lp-role-teacher .lrs-block")[3].TextContent);
    }

    [Fact]
    public void WithoutTheHallSearch_TheTeacherIsNotInvitedToLeaveAHallRequest()
    {
        var cut = RenderWith(ReleaseFlags.LeasingSeekHall);

        Assert.DoesNotContain(Seek("Home.Seek.TeacherHall"), cut.Find("#lp-role-teacher").TextContent);
        Assert.Equal(["/шукають-зал"], Links(cut, "space"));
    }

    [Fact]
    public void TheTeacherSearchFlag_LinksTheSpacesLeadersBlock()
    {
        var cut = RenderWith(ReleaseFlags.RelationshipsSeekTeacher);

        Assert.Equal(["/шукають-викладачів"], Links(cut, "space"));
        Assert.Contains(Seek("Home.Seek.SpaceTeacher"), cut.FindAll("#lp-role-space .lrs-block")[4].TextContent);
    }
}
