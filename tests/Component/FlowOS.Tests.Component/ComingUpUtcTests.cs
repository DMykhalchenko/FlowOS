namespace FlowOS.Tests.Component;

public class ComingUpUtcTests : FlowOSTestContext
{
    // #8415 — in the last hour of the studio day an hour from now is TOMORROW, a row the calendar's today panel does not draw.
    [Theory]
    [InlineData("2026-10-23T20:54:00Z")]
    [InlineData("2026-10-23T20:59:59Z")]
    [InlineData("2026-10-23T21:00:00Z")]
    [InlineData("2026-10-23T12:00:00Z")]
    [InlineData("2026-01-15T21:54:00Z")]
    [InlineData("2026-10-25T20:30:00Z")]
    [InlineData("2026-10-25T21:30:00Z")]
    public void ComingUpUtc_StaysInsideTheStudioDayItWasAskedAt(string at)
    {
        var now = DateTimeOffset.Parse(at);

        var row = ComingUpUtc(now);

        Assert.Equal(StudioClock.ToDisplay(now).Date, StudioClock.ToDisplay(row).Date);
        Assert.True(row >= now);
    }

    [Fact]
    public void ComingUpUtc_IsAnHourAheadWhenTheDayHasRoom()
    {
        var now = DateTimeOffset.Parse("2026-10-23T12:00:00Z");

        Assert.Equal(now.AddHours(1), ComingUpUtc(now));
    }
}
