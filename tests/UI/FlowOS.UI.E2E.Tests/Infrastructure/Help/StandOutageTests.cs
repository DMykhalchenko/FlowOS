using FlowOS.UI.E2E.Tests.Infrastructure.Help;

namespace FlowOS.UI.E2E.Tests.Scenarios;

// #11635 — what counts as the stand being down, and how long it is waited for. Pure: no browser, runs in every gate.
public sealed class StandOutageTests
{
    private readonly List<TimeSpan> _waited = [];

    private StandOutage Outage() => new(pause =>
    {
        _waited.Add(pause);
        return Task.CompletedTask;
    });

    private static Func<Task<string?>> Answers(params string?[] answers)
    {
        var queue = new Queue<string?>(answers);
        return () => Task.FromResult(queue.Dequeue());
    }

    [Theory]
    [InlineData(200, false)]
    [InlineData(404, false)]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(530, true)]
    public void OnlyAnErrorOfTheServerOrItsEdge_IsTheStand(int status, bool expected) => Assert.Equal(expected, StandOutage.IsErrorStatus(status));

    [Fact]
    public async Task APageThatOpens_IsNotWaitedFor()
    {
        Assert.Null(await Outage().OpenAsync(Answers((string?)null)));
        Assert.Empty(_waited);
    }

    [Fact]
    public async Task ARestartThatEnds_CostsAWait_AndNoReport()
    {
        Assert.Null(await Outage().OpenAsync(Answers("HTTP 502", "HTTP 530", null)));
        Assert.Equal(StandOutage.Waits.Take(2), _waited);
    }

    [Fact]
    public async Task AStandThatStaysDown_IsReportedAfterEveryWait_AndTheNextPagesAreAskedOnce()
    {
        var outage = Outage();

        Assert.Equal("HTTP 530", await outage.OpenAsync(Answers("HTTP 502", "HTTP 502", "HTTP 502", "HTTP 530")));
        Assert.Equal(StandOutage.Waits, _waited);

        Assert.Equal("HTTP 502", await outage.OpenAsync(Answers("HTTP 502")));
        Assert.Equal(StandOutage.Waits.Count, _waited.Count);
    }

    [Fact]
    public async Task AStandThatCameBack_IsWaitedForAgain()
    {
        var outage = Outage();
        await outage.OpenAsync(Answers("HTTP 502", "HTTP 502", "HTTP 502", "HTTP 502"));
        await outage.OpenAsync(Answers((string?)null));
        _waited.Clear();

        Assert.Null(await outage.OpenAsync(Answers("HTTP 502", null)));
        Assert.Equal(StandOutage.Waits.Take(1), _waited);
    }
}
