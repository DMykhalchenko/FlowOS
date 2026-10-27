// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// D16-R6 / DEC-380 — the Web answer to Scheduling's «is this window closed by a rental»: closed ONLY when the hall's terms say the own schedule does not win AND a CONFIRMED
// rental overlaps. The doubles are the repositories at Leasing's edge; the terms and the request are the real aggregates.
public sealed class HallRentalClosureTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 10, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(2);

    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly IHallRentalRequestRepository _requests = Substitute.For<IHallRentalRequestRepository>();
    private readonly ILeasedHostGrantRepository _grants = Substitute.For<ILeasedHostGrantRepository>();
    private readonly TenantId _studio = TenantId.New();
    private readonly HallId _hall = HallId.New();

    private HallRentalClosure Closure() => new(_terms, _requests, _grants);

    private void GivenLiveGrant(bool any) =>
        _grants.ListForHallAsync(_studio, _hall, Start, End, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<LeasedHostGrant>>(
            any ? [LeasedHostGrant.Project(Guid.NewGuid(), _studio, PlatformActorId.New(), _hall, 0, Start.AddDays(-1), End.AddDays(1), Now)] : []));

    private void GivenTerms(bool ownScheduleWins) =>
        _terms.ResolveAsync(_studio, _hall.Value, Arg.Any<CancellationToken>()).Returns(
            RentalTerms.Create(_studio, null, 35_000, 45_000, new TimeOnly(18, 0), 22 * 60, false, ConfirmationMode.Auto, 24, [], RentalHours.AllDay, true, Now, RentalTerms.StepMinutes, ownScheduleWins));

    private void GivenConfirmedRental(bool any)
    {
        var rented = any ? new List<HallRentalRequest> { Confirmed() } : [];
        _requests.ListConfirmedOverlappingAsync(_studio, _hall.Value, Start, End, null, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>(rented));
    }

    private HallRentalRequest Confirmed()
    {
        var request = HallRentalRequest.Request(_studio, PlatformActorId.New(), _hall.Value, Start, End, 24, Now);
        request.Confirm(70_000, HostLeaseId.New(), Now.AddMinutes(1));
        return request;
    }

    [Fact]
    public async Task OwnScheduleNotWinning_AndAConfirmedRental_ClosesTheWindow()
    {
        GivenLiveGrant(any: true);
        GivenTerms(ownScheduleWins: false);
        GivenConfirmedRental(any: true);

        Assert.True(await Closure().IsClosedByRentalAsync(_studio, _hall, Start, End, CancellationToken.None));
    }

    // The positive half of each absence below is the test above: the same fixture CAN answer true.
    [Fact]
    public async Task OwnScheduleNotWinning_ButNoConfirmedRental_LeavesTheWindowOpen()
    {
        GivenLiveGrant(any: true);
        GivenTerms(ownScheduleWins: false);
        GivenConfirmedRental(any: false);

        Assert.False(await Closure().IsClosedByRentalAsync(_studio, _hall, Start, End, CancellationToken.None));
    }

    [Fact]
    public async Task OwnScheduleWinning_NeverClosesTheWindow_AndDoesNotEvenLookForRentals()
    {
        GivenLiveGrant(any: true);
        GivenTerms(ownScheduleWins: true);
        GivenConfirmedRental(any: true);

        Assert.False(await Closure().IsClosedByRentalAsync(_studio, _hall, Start, End, CancellationToken.None));
        await _requests.DidNotReceiveWithAnyArgs().ListConfirmedOverlappingAsync(default, default, default, default, default, default);
    }

    [Fact]
    public async Task AHallWithNoTerms_IsNeverClosed()
    {
        GivenLiveGrant(any: true);
        _terms.ResolveAsync(_studio, _hall.Value, Arg.Any<CancellationToken>()).Returns((RentalTerms?)null);

        Assert.False(await Closure().IsClosedByRentalAsync(_studio, _hall, Start, End, CancellationToken.None));
    }

    // DEC-098 — the common case: no grant of the hall meets the window, so nothing can be rented there and Leasing is not read at all (the terms schema need not even exist).
    [Fact]
    public async Task AWindowNoGrantMeets_IsOpen_WithoutAskingLeasing()
    {
        GivenLiveGrant(any: false);
        GivenTerms(ownScheduleWins: false);
        GivenConfirmedRental(any: true);

        Assert.False(await Closure().IsClosedByRentalAsync(_studio, _hall, Start, End, CancellationToken.None));
        await _terms.DidNotReceiveWithAnyArgs().ResolveAsync(default, default, default);
        await _requests.DidNotReceiveWithAnyArgs().ListConfirmedOverlappingAsync(default, default, default, default, default, default);
    }
}
