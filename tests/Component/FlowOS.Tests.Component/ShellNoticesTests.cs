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
    public void ALifeUnderFiveSeconds_IsRaisedToFive()
    {
        var notices = Notices();
        notices.ShowToast("Gone", "Undo", Undo, TimeSpan.FromSeconds(1));

        _time.Advance(TimeSpan.FromSeconds(4.9));
        Assert.NotNull(notices.Toast);
        _time.Advance(TimeSpan.FromSeconds(0.2));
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
    // D52-R11 (#8762 layer 9): the command of an irreversible step is held while its toast lives.
    private static (Func<Task> Commit, Task Sent, Func<int> Count) Command()
    {
        var sent = new TaskCompletionSource();
        var count = 0;
        return (() => { Interlocked.Increment(ref count); sent.TrySetResult(); return Task.CompletedTask; }, sent.Task, () => Volatile.Read(ref count));
    }

    [Fact]
    public async Task ADeferredToast_SendsItsCommand_WhenItsClockEnds_AndNotBefore()
    {
        var notices = Notices();
        var (commit, sent, count) = Command();
        notices.ShowDeferredToast("Left", "Cancel", commit, Undo);

        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(0, count());

        _time.Advance(TimeSpan.FromSeconds(2));
        await sent.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count());
    }

    [Fact]
    public async Task ADeferredToast_CancelledFromItsAction_NeverSendsItsCommand()
    {
        var notices = Notices();
        var (commit, _, count) = Command();
        var cancelled = false;
        notices.ShowDeferredToast("Left", "Cancel", commit, () => { cancelled = true; return Task.CompletedTask; });
        var toast = notices.Toast!;

        notices.DismissToast(toast, commit: false);
        await toast.Undo!();
        _time.Advance(TimeSpan.FromSeconds(30));
        await Task.Delay(100);

        Assert.True(cancelled);
        Assert.Equal(0, count());
    }

    [Fact]
    public async Task ADeferredToast_TakenOverByAnotherToast_SendsItsCommand()
    {
        var notices = Notices();
        var (commit, sent, count) = Command();
        notices.ShowDeferredToast("Left", "Cancel", commit, Undo);

        notices.ShowToast("Something else");

        await sent.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count());
    }

    [Fact]
    public async Task ADeferredToast_WhenTheCircuitEnds_SendsItsCommand()
    {
        var notices = Notices();
        var (commit, sent, count) = Command();
        notices.ShowDeferredToast("Left", "Cancel", commit, Undo);

        notices.Dispose();

        await sent.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count());
    }
}
