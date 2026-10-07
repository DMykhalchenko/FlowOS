using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class MeetingLinkTests
{
    [Theory]
    [InlineData("https://zoom.us/j/123456789?room=main")]
    [InlineData("https://meet.google.com/abc-defg-hij")]
    [InlineData("https://jitsi.my-studio.com.ua/room")]
    [InlineData("  https://teams.microsoft.com/l/meetup-join/x  ")]
    public void Create_AcceptsPublicHttpsLink(string raw)
    {
        var link = MeetingLink.Create(raw);

        Assert.Equal(raw.Trim(), link.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("zoom.us/j/1")]
    [InlineData("http://zoom.us/j/1")]
    [InlineData("ftp://zoom.us/j/1")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@zoom.us/j/1")]
    [InlineData("https://zoom.us:8443/j/1")]
    [InlineData("https://127.0.0.1/room")]
    [InlineData("https://10.0.0.5/room")]
    [InlineData("https://192.168.1.10/room")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://2130706433/")]
    [InlineData("https://0x7f.1/")]
    [InlineData("https://127.0.0.1./room")]
    [InlineData("https://192.168.0.1./room")]
    [InlineData("https://169.254.169.254./latest")]
    [InlineData("https://zoom.1234/room")]
    [InlineData("https://[::1]/room")]
    [InlineData("https://[fd00::1]/room")]
    [InlineData("https://localhost/room")]
    [InlineData("https://studio/room")]
    [InlineData("https://app.localhost/room")]
    [InlineData("https://nas.local/room")]
    [InlineData("https://vault.internal/room")]
    [InlineData("https://router.lan/room")]
    [InlineData("https://zoom.us/j/1 2")]
    [InlineData("https://zoom.us/j/\n1")]
    public void Create_RefusesAnythingThatIsNotAPublicHttpsRoom(string? raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MeetingLink.Create(raw));

        Assert.Equal("schedule.meeting_link_invalid", ex.Message);
    }

    [Fact]
    public void Create_RefusesOverlongLink()
    {
        var raw = "https://zoom.us/j/" + new string('a', MeetingLink.MaxLength);

        var ex = Assert.Throws<InvalidOperationException>(() => MeetingLink.Create(raw));

        Assert.Equal("schedule.meeting_link_too_long", ex.Message);
    }

    [Fact]
    public void ToString_NeverPrintsTheLink()
    {
        var link = MeetingLink.Create("https://zoom.us/j/123456789?room=hidden-marker");

        Assert.DoesNotContain("hidden-marker", link.ToString());
        Assert.DoesNotContain("hidden-marker", $"{link}");
    }
}
