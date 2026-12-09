// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #12320 layer 1 — the expiry sweep. The real aggregate, a double for the repository: what is pinned is what the sweep DOES with a due row
// (expire it, commit it alone) and what it leaves (a row another writer resolved first, one that is not due).
public sealed class ExpireHallSeekRequestsHandlerTests
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly IHallSeekRepository _repo = Substitute.For<IHallSeekRepository>();

    private static HallSeekRequest Request() =>
        HallSeekRequest.Publish(
            PlatformActorId.New(),
            new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.Evening, null),
            new HallSeekPlace("kyiv", null),
            HallSeekDuration.OneHour,
            HallSeekArrangement.OneOff,
            null,
            4,
            [],
            null,
            Sent);

    private ExpireHallSeekRequestsHandler Sweeper() => new(_repo, NullLogger<ExpireHallSeekRequestsHandler>.Instance);

    [Fact]
    public async Task ExpiresEveryDueRequest_AndCommitsEachOnItsOwn()
    {
        var first = Request();
        var second = Request();
        var now = Sent.AddDays(31);
        _repo.GetOpenDueAsync(now, ExpireHallSeekRequestsCommand.DefaultBatchSize, Arg.Any<CancellationToken>())
            .Returns([first, second]);
        _repo.TrySaveConcurrentlyAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>()).Returns(true);

        var expired = await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now), CancellationToken.None);

        Assert.Equal(2, expired);
        Assert.Equal(HallSeekStatus.Expired, first.Status);
        Assert.Equal(HallSeekStatus.Expired, second.Status);
        await _repo.Received(1).TrySaveConcurrentlyAsync(first, Arg.Any<CancellationToken>());
        await _repo.Received(1).TrySaveConcurrentlyAsync(second, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACommitThatLostItsRace_IsNotCounted_AndDoesNotStopTheRest()
    {
        var lost = Request();
        var won = Request();
        var now = Sent.AddDays(31);
        _repo.GetOpenDueAsync(now, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([lost, won]);
        _repo.TrySaveConcurrentlyAsync(lost, Arg.Any<CancellationToken>()).Returns(false);
        _repo.TrySaveConcurrentlyAsync(won, Arg.Any<CancellationToken>()).Returns(true);

        var expired = await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now), CancellationToken.None);

        Assert.Equal(1, expired);
        await _repo.Received(1).TrySaveConcurrentlyAsync(won, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NothingDue_ExpiresNothing_AndSavesNothing()
    {
        var now = Sent.AddDays(1);
        _repo.GetOpenDueAsync(now, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        var expired = await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now), CancellationToken.None);

        Assert.Equal(0, expired);
        await _repo.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<HallSeekRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AskForTheBatchSizeOfTheCommand()
    {
        var now = Sent.AddDays(31);
        _repo.GetOpenDueAsync(now, 7, Arg.Any<CancellationToken>()).Returns([]);

        await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now, 7), CancellationToken.None);

        await _repo.Received(1).GetOpenDueAsync(now, 7, Arg.Any<CancellationToken>());
    }

    // D52-X63x (4), #12476: «closes when the window passes» — the freed window the notice told the teacher about.
    [Fact]
    public async Task ARequestWhoseFreedWindowHasPassed_IsExpired_AndCommittedOnItsOwn()
    {
        var request = Request();
        var windowEnd = Sent.AddDays(3);
        var now = windowEnd.AddMinutes(1);
        _repo.GetOpenDueAsync(now, ExpireHallSeekRequestsCommand.DefaultBatchSize, Arg.Any<CancellationToken>()).Returns([]);
        _repo.GetOpenWindowPassedAsync(now, ExpireHallSeekRequestsCommand.DefaultBatchSize, Arg.Any<CancellationToken>()).Returns([(request, windowEnd)]);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(true);

        var expired = await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now), CancellationToken.None);

        Assert.Equal(1, expired);
        Assert.Equal(HallSeekStatus.Expired, request.Status);
        Assert.Contains(request.DomainEvents, e => e is FlowOS.Modules.Leasing.Domain.Events.HallSeekRequestExpired);
    }

    [Fact]
    public async Task AWindowRequestAnotherWriterResolvedFirst_IsNotCounted()
    {
        var request = Request();
        var now = Sent.AddDays(4);
        _repo.GetOpenDueAsync(now, ExpireHallSeekRequestsCommand.DefaultBatchSize, Arg.Any<CancellationToken>()).Returns([]);
        _repo.GetOpenWindowPassedAsync(now, ExpireHallSeekRequestsCommand.DefaultBatchSize, Arg.Any<CancellationToken>()).Returns([(request, Sent.AddDays(3))]);
        _repo.TrySaveConcurrentlyAsync(request, Arg.Any<CancellationToken>()).Returns(false);

        Assert.Equal(0, await Sweeper().HandleAsync(new ExpireHallSeekRequestsCommand(now), CancellationToken.None));
    }
}
