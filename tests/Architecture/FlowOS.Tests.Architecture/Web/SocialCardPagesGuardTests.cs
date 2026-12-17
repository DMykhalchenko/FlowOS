namespace FlowOS.Tests.Architecture.Web;

// #7545: the public page types link their own card, built by the same builder the endpoint's source uses — a page that printed another URL would link a card the endpoint refuses.
public sealed class SocialCardPagesGuardTests
{
    private static string Read(string relative) => File.ReadAllText(System.IO.Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", relative));

    [Theory]
    [InlineData("Components/Pages/Public/StudioPublicHomePage.razor", "SocialCardKind.Space", "SocialCardBuilders.Space(")]
    [InlineData("Components/Pages/Public/PractitionerPublicProfilePage.razor", "SocialCardKind.Instructor", "SocialCardBuilders.Instructor(")]
    [InlineData("Components/Pages/Public/BookingPage.razor", "SocialCardKind.Event", "SocialCardBuilders.Event(")]
    [InlineData("Components/Pages/Public/VenuelessBookingPage.razor", "SocialCardKind.Event", "SocialCardBuilders.VenuelessEvent(")]
    public void EachPageType_LinksItsOwnCard_ThroughTheSharedBuilder(string page, string kind, string builder)
    {
        var markup = Read(page);

        Assert.Contains("SocialCardKey.Path(" + kind, markup);
        Assert.Contains(builder, markup);
        Assert.Contains("property=\"og:image\" content=\"@cardUrl\"", markup);
    }

    [Fact]
    public void TheThreeSources_AreRegistered()
    {
        var program = CompositionRootText.Read(FindRepoRoot());

        foreach (var source in new[] { "SpaceSocialCardSource", "InstructorSocialCardSource", "EventSocialCardSource" })
            Assert.Contains("ISocialCardSource, FlowOS.Web.SEO.SocialCards." + source + ">", program);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
