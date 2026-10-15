using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-L1 (#7752) — the toast's clock and the polite announcement, on a clock the test owns.
public sealed class ShellNoticesTests
{
    private readonly ManualTimeProvider _time = new();

    private ShellNotices Notices() => new(_time);

    private static Task Undo() => Task.CompletedTask;

    [Fact]
    public void AToast_LivesTenSecondsAtMost()
    {
        var notices = Notices();
        notices.ShowToast("Gone", "Undo", Undo);

        _time.Advance(TimeSpan.FromSeconds(9.9));
        Assert.NotNull(notices.Toast);

        _time.Advance(TimeSpan.FromSeconds(0.2));
        Assert.Null(notices.Toast);
    }

    [Fact]
    public void ALongerLifeThanTheCanonAllows_IsRefused()
    {
        var notices = Notices();
        notices.ShowToast("Gone", "Undo", Undo, TimeSpan.FromMinutes(1));

        _time.Advance(ShellNotices.MaxToastLifetime + TimeSpan.FromMilliseconds(1));

        Assert.Null(notices.Toast);
    }

    [Fact]
    public void AShorterLife_IsHonoured()
    {
        var notices = Notices();
        notices.ShowToast("Gone", "Undo", Undo, TimeSpan.FromSeconds(5));

        _time.Advance(TimeSpan.FromSeconds(4));
        Assert.NotNull(notices.Toast);
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(notices.Toast);
    }

    [Fact]
    public void ANewToast_ReplacesTheOldOne_AndTheOldClockDoesNotDismissIt()
    {
        var notices = Notices();
        notices.ShowToast("First", "Undo", Undo);
        _time.Advance(TimeSpan.FromSeconds(8));

        notices.ShowToast("Second", "Undo", Undo);
        _time.Advance(TimeSpan.FromSeconds(5));

        // The first toast's own ten seconds are over by now; the second has five left.
        Assert.Equal("Second", notices.Toast?.Text);
    }

    [Fact]
    public void WhilePaused_TheToastStays_AndResumingKeepsTheTimeThatWasLeft()
    {
        var notices = Notices();
        notices.ShowToast("Gone", "Undo", Undo);
        _time.Advance(TimeSpan.FromSeconds(6));

        notices.PauseToast();
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.NotNull(notices.Toast);

        notices.ResumeToast();
        _time.Advance(TimeSpan.FromSeconds(3));
        Assert.NotNull(notices.Toast);
        _time.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(notices.Toast);
    }

    [Fact]
    public void Dismissing_AToastThatIsAlreadyReplaced_IsANoOp()
    {
        var notices = Notices();
        notices.ShowToast("First", "Undo", Undo);
        var first = notices.Toast;
        notices.ShowToast("Second", "Undo", Undo);

        notices.DismissToast(first);

        Assert.Equal("Second", notices.Toast?.Text);
    }

    [Fact]
    public void TheSameSentenceTwice_IsANewAnnouncement()
    {
        var notices = Notices();
        notices.Announce("Cancelled");
        var first = notices.AnnouncementVersion;

        notices.Announce("Cancelled");

        Assert.NotEqual(first, notices.AnnouncementVersion);
    }

    [Fact]
    public void AnEmptyAnnouncement_IsNotMade()
    {
        var notices = Notices();
        notices.Announce("   ");

        Assert.Null(notices.Announcement);
        Assert.Equal(0, notices.AnnouncementVersion);
    }
}
