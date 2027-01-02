using System.Text.Json;
using FlowOS.Web.Platform;

namespace FlowOS.Tests.Component;

/// <summary>
/// Which of FlowOS's own social accounts the public footer is allowed to link (#5617).
/// </summary>
/// <remarks>
/// The interesting cases are the ones that must produce NOTHING. An unset account has to render no link
/// at all rather than a placeholder — #5096 and #4911 both fixed that in this exact footer, because
/// inside a labelled cluster of destinations a non-destination is worse than a 404: the label promises
/// its members are places you can go. And a malformed value has to be dropped rather than emitted,
/// because a relative href resolves against our own host and produces a footer link to a FlowOS page
/// that does not exist — harder to notice than an obviously missing link, since nobody clicks their own
/// footer.
/// </remarks>
public sealed class PublicSocialLinksOptionsTests
{
    [Fact]
    public void Nothing_is_configured_by_default()
        => Assert.Empty(new PublicSocialLinksOptions().Configured);

    [Fact]
    public void Only_the_accounts_that_exist_are_linked()
    {
        var options = new PublicSocialLinksOptions { LinkedIn = "https://www.linkedin.com/company/flowos" };

        var (label, url) = Assert.Single(options.Configured);

        Assert.Equal("LinkedIn", label);
        Assert.Equal("https://www.linkedin.com/company/flowos", url);
    }

    [Fact]
    public void Order_is_stable_so_the_footer_does_not_reshuffle_between_stands()
    {
        var options = new PublicSocialLinksOptions
        {
            YouTube = "https://www.youtube.com/@flowos",
            Threads = "https://www.threads.net/@flowos",
            Instagram = "https://instagram.com/flowos",
            Facebook = "https://facebook.com/flowos",
            LinkedIn = "https://linkedin.com/company/flowos",
        };

        Assert.Equal(
            ["LinkedIn", "Facebook", "Instagram", "Threads", "YouTube"],
            options.Configured.Select(link => link.Label));
    }

    [Fact]
    public void Threads_is_linked_under_its_own_name_when_set()
    {
        var (label, url) = Assert.Single(
            new PublicSocialLinksOptions { Threads = "https://www.threads.net/@flowos" }.Configured);

        Assert.Equal("Threads", label);
        Assert.Equal("https://www.threads.net/@flowos", url);
    }

    [Fact]
    public void YouTube_is_linked_under_its_own_name_when_set()
    {
        var (label, url) = Assert.Single(
            new PublicSocialLinksOptions { YouTube = "https://www.youtube.com/@flowos" }.Configured);

        Assert.Equal("YouTube", label);
        Assert.Equal("https://www.youtube.com/@flowos", url);
    }

    [Fact]
    public void Unset_threads_and_youtube_leave_the_three_configured_accounts_alone()
    {
        var options = new PublicSocialLinksOptions
        {
            LinkedIn = "https://linkedin.com/company/flowos",
            Facebook = "https://facebook.com/flowos",
            Instagram = "https://instagram.com/flowos",
        };

        Assert.Equal(["LinkedIn", "Facebook", "Instagram"], options.Configured.Select(link => link.Label));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("linkedin.com/company/flowos")]   // no scheme — would resolve against our own host
    [InlineData("/company/flowos")]               // site-relative — same failure, more convincingly
    [InlineData("javascript:alert(1)")]           // a scheme, and not one a footer link may carry
    public void A_value_that_is_not_an_absolute_web_url_is_dropped(string value)
        => Assert.Empty(new PublicSocialLinksOptions { Facebook = value, Threads = value, YouTube = value }.Configured);

    [Fact]
    public void The_shipped_settings_link_all_five_accounts_in_the_order_of_the_boards()
    {
        using var settings = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web", "appsettings.json")),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var shipped = settings.RootElement.GetProperty("Public").GetProperty("Social")
            .Deserialize<PublicSocialLinksOptions>()!;

        Assert.Equal(
            [
                ("LinkedIn", "https://www.linkedin.com/company/flowos-in-ua/"),
                ("Facebook", "https://www.facebook.com/flowos.in.ua"),
                ("Instagram", "https://www.instagram.com/flowos.in.ua"),
                ("Threads", "https://www.threads.com/@flowos.in.ua"),
                ("YouTube", "https://www.youtube.com/@FlowOS-Tube"),
            ],
            shipped.Configured);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FlowOS.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("repository root not found");
    }
}
