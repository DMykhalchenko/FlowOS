using FlowOS.Modules.Platform.Domain.Releases;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class ReleasePublicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Publish_Announced_RaisesOneEvent_WithSortedDistinctAudiencesAndIssueNumbers()
    {
        var publication = ReleasePublication.Publish(
            "2026-W41",
            [ReleaseAudiences.Studio, ReleaseAudiences.Client, ReleaseAudiences.Studio],
            [6988, 6932, 6988],
            announce: true,
            Now);

        var raised = Assert.IsType<ReleaseNotePublished>(Assert.Single(publication.DomainEvents));
        Assert.Equal("2026-W41", raised.WindowId);
        Assert.Equal(publication.Id, raised.PublicationId);
        Assert.Equal(["client", "studio"], raised.Audiences);
        Assert.Equal([6932, 6988], raised.IssueNumbers);
        Assert.Equal(Now, raised.PublishedAtUtc);
        Assert.True(publication.Announced);
    }

    [Fact]
    public void Publish_AsABaseline_RecordsTheWindowButRaisesNothing()
    {
        var publication = ReleasePublication.Publish("2026-W40", [ReleaseAudiences.Client], [1], announce: false, Now);

        Assert.Empty(publication.DomainEvents);
        Assert.False(publication.Announced);
        Assert.Equal("2026-W40", publication.WindowId);
    }

    [Fact]
    public void Publish_AWindowWithNoEntries_IsStillAPublication()
    {
        var publication = ReleasePublication.Publish("2026-W42", [], [], announce: true, Now);

        var raised = Assert.IsType<ReleaseNotePublished>(Assert.Single(publication.DomainEvents));
        Assert.Empty(raised.Audiences);
        Assert.Empty(raised.IssueNumbers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-41")]
    [InlineData("2026-W4")]
    [InlineData("W41-2026")]
    [InlineData("2026-W41 ")]
    public void Publish_RefusesAMalformedWindowId(string windowId)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ReleasePublication.Publish(windowId, [], [], announce: true, Now));

        Assert.Equal("release.window_invalid", ex.Message);
    }

    [Fact]
    public void Publish_RefusesAnUnknownAudience()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ReleasePublication.Publish("2026-W41", ["internal"], [], announce: true, Now));

        Assert.Equal("release.audience_unknown", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Publish_RefusesANonPositiveIssueNumber(int number)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => ReleasePublication.Publish("2026-W41", [], [number], announce: true, Now));

        Assert.Equal("release.issue_number_invalid", ex.Message);
    }
}
