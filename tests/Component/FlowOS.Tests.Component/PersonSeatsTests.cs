// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PersonSeatsTests : BunitContext
{
    [Fact]
    public void BothParts_AreSeparate_AndReadAsOneLine()
    {
        var cut = Render<PersonSeats>(p => p.Add(x => x.Person, "Олена Коваль").Add(x => x.Seats, "6 місць"));

        Assert.Equal("Олена Коваль · 6 місць", cut.Find(".prs").TextContent);
        Assert.Equal("Олена Коваль", cut.Find(".prs-person").TextContent);
        Assert.Equal(" · ", cut.Find(".prs-seats .prs-dot").TextContent);
    }

    [Theory]
    [InlineData("Олена Коваль", null, "Олена Коваль")]
    [InlineData("Олена Коваль", "", "Олена Коваль")]
    [InlineData(null, "6 місць", "6 місць")]
    [InlineData(" ", "6 місць", "6 місць")]
    public void OnePart_StandsAloneWithoutTheDot(string? person, string? seats, string expected)
    {
        var cut = Render<PersonSeats>(p => p.Add(x => x.Person, person).Add(x => x.Seats, seats));

        Assert.Equal(expected, cut.Markup.Trim());
    }

    // bUnit sees no CSS: the seats never shrink and the line may wrap, and both hosts clip, which is what hides the dot at the start of a line.
    [Fact]
    public void TheSeatsAreNeverCut_AndTheHostsClipTheDot()
    {
        var css = Read("FlowOS.Web.UI", "Components", "Shared", "PersonSeats.razor.css");
        Assert.Matches(@"\.prs\s*\{[^}]*flex-wrap:\s*wrap", css);
        Assert.Matches(@"\.prs-seats\s*\{\s*flex:\s*none;\s*\}", css);
        Assert.Matches(@"\.prs-person,\s*\.prs-seats,\s*\.prs-dot\s*\{\s*line-height:\s*15px", css);   // two lines inside the 56px row
        Assert.Matches(@"\.prs-person\s*\{[^}]*text-overflow:\s*ellipsis", css);

        Assert.Matches(@"\.pcr-who\s*\{[^}]*overflow:\s*hidden", Read("FlowOS.Web.UI", "Components", "Shared", "PublicClassRow.razor.css"));
        Assert.Matches(@"\.shs-who\s*\{[^}]*overflow:\s*hidden", Read("FlowOS.Web.UI", "Components", "Pages", "Public", "StudioScheduleSheet.razor.css"));
    }

    private static string Read(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", "Web", .. path]));
    }
}
