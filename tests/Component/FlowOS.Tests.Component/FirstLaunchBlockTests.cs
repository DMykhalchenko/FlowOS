using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7363 (D16-E2) — the first-launch block: «З чого почнемо?» over exactly the three paths of the board FirstRun.
public sealed class FirstLaunchBlockTests : FlowOSTestContext
{
    [Fact]
    public void Block_ShowsTheThreePaths_AndTheLaterLine()
    {
        Services.AddSingleton<IStudentClient>(Substitute.For<IStudentClient>());

        var cut = Render<FirstLaunchBlock>();

        var hrefs = cut.FindAll("a.asr").Select(a => a.GetAttribute("href") ?? string.Empty).ToArray();
        Assert.Equal(["/practitioners", "/activate", "/onboarding/host"], hrefs);
        Assert.Single(cut.FindAll(".flb-later"));
        Assert.NotEmpty(cut.Find(".flb-sub").TextContent);
    }
}
