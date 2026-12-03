using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #7337 / DEC-228 item 1 — a teacher asks for a window of a hall; the studio confirms or declines; either side cancels.
// Times are anchored to the clock because a request for a window that has begun is refused.
public sealed class HallRentalRequestTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();

    // On the half-hour grid: a request off it is refused (DEC-284 D28-K16), and the clock here is not on it.
    private static DateTimeOffset Start
    {
        get
        {
            var day = Now.AddDays(2);
            return new DateTimeOffset(day.Year, day.Month, day.Day, day.Hour, 0, 0, TimeSpan.Zero);
        }
    }

    private static HallRentalRequest Pending() =>
        HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), 24, Now);

    [Fact]
    public void Request_TakesTheFreeCancelWindowAsASnapshot_AndCarriesItOnTheCancellation()
    {
        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), 12, Now);
        request.Cancel(RentalParty.Requester, "changed_mind", Now);

        Assert.Equal(12, request.FreeCancelHours);
        Assert.Equal(12, request.DomainEvents.OfType<HallRentalCancelled>().Single().FreeCancelHours);
    }

    // DEC-379 — the host's minimum: shorter is refused with its own key, never rounded up; a window of exactly the minimum or longer is taken.
    [Theory]
    [InlineData(30, 60)]
    [InlineData(30, 90)]
    public void Request_RefusesAWindowShorterThanTheHostsMinimum(int windowMinutes, int minimumMinutes)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddMinutes(windowMinutes), 24, Now, null, minimumMinutes));

        Assert.Equal("hall_rental.window_below_minimum", ex.Message);
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(90, 60)]
    [InlineData(30, 30)]
    public void Request_TakesAWindowOfAtLeastTheMinimum(int windowMinutes, int minimumMinutes)
    {
        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddMinutes(windowMinutes), 24, Now, null, minimumMinutes);

        Assert.Equal(HallRentalStatus.Pending, request.Status);
    }

    [Fact]
    public void Request_WithoutAMinimum_StillTakesOneStep()
    {
        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddMinutes(30), 24, Now);

        Assert.Equal(HallRentalStatus.Pending, request.Status);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(RentalTerms.MaxFreeCancelHours + 1)]
    public void Request_RefusesAWindowNoTermsCouldHold(int hours)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start.AddHours(1), hours, Now));

        Assert.Equal("hall_rental.free_cancel_hours_invalid", ex.Message);
    }

    [Fact]
    public void Request_IsPending_OwnedByTheLandlord_AndRaisesTheFact()
    {
        var request = Pending();

        Assert.Equal(HallRentalStatus.Pending, request.Status);
        Assert.Equal(Landlord, request.TenantId);
        Assert.Equal(Teacher, request.RequesterActorId);
        Assert.Equal(Hall, request.HallId);
        Assert.Null(request.PriceKopecks);
        Assert.Null(request.HostLeaseId);
        var raised = Assert.IsType<HallRentalRequested>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, raised.RequestId);
        Assert.Equal(Start, raised.WindowStartUtc);
    }

    [Theory]
    [InlineData("requester", "hall_rental.requester_required")]
    [InlineData("hall", "hall_rental.hall_required")]
    [InlineData("window", "hall_rental.invalid_window")]
    [InlineData("past", "hall_rental.window_in_past")]
    public void Request_RefusesWhatCouldNeverBeConfirmed(string what, string error)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => what switch
        {
            "requester" => HallRentalRequest.Request(Landlord, new PlatformActorId(Guid.Empty), Hall, Start, Start.AddHours(1), 24, Now),
            "hall" => HallRentalRequest.Request(Landlord, Teacher, Guid.Empty, Start, Start.AddHours(1), 24, Now),
            "window" => HallRentalRequest.Request(Landlord, Teacher, Hall, Start, Start, 24, Now),
            _ => HallRentalRequest.Request(Landlord, Teacher, Hall, Now.AddMinutes(-5), Now.AddHours(1), 24, Now),
        });

        Assert.Equal(error, ex.Message);
    }

    // DEC-284 D28-K16 (owner 2026-10-18): a request is refused, not rounded, when it is off the half-hour grid of the studio's clock.
    [Theory]
    [InlineData(10, 90, "hall_rental.window_not_on_step")]
    [InlineData(0, 20, "hall_rental.window_not_on_step")]
    [InlineData(0, 15, "hall_rental.window_not_on_step")]
    [InlineData(30, 31, "hall_rental.window_not_on_step")]
    public void Request_OffTheHalfHourGrid_IsRefused(int startMinute, int minutes, string error)
    {
        var start = Start.AddMinutes(startMinute);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            HallRentalRequest.Request(Landlord, Teacher, Hall, start, start.AddMinutes(minutes), 24, Now));

        Assert.Equal(error, ex.Message);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(0, 90)]
    [InlineData(30, 60)]
    public void Request_OnTheHalfHourGrid_IsAccepted(int startMinute, int minutes)
    {
        var start = Start.AddMinutes(startMinute);

        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, start, start.AddMinutes(minutes), 24, Now);

        Assert.Equal(HallRentalStatus.Pending, request.Status);
    }

    [Fact]
    public void Request_TheGridIsTheStudiosClock_NotUtc()
    {
        var nepal = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");
        var day = Now.AddDays(2);
        var localStart = new DateTime(day.Year, day.Month, day.Day, 18, 0, 0, DateTimeKind.Unspecified);
        var start = new DateTimeOffset(localStart, nepal.GetUtcOffset(localStart));

        var request = HallRentalRequest.Request(Landlord, Teacher, Hall, start, start.AddMinutes(90), 24, Now, nepal);
        Assert.Equal(HallRentalStatus.Pending, request.Status);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            HallRentalRequest.Request(Landlord, Teacher, Hall, start, start.AddMinutes(90), 24, Now));
        Assert.Equal("hall_rental.window_not_on_step", ex.Message);
    }

    // The lease's own horizon (six months on the studio calendar) is asked at the door, so a request that could never be
    // confirmed is not left Pending for a host to find out.
    [Fact]
    public void Request_BeyondTheLeaseHorizon_IsRefused()
    {
        var far = Now.AddMonths(8);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            HallRentalRequest.Request(Landlord, Teacher, Hall, far, far.AddHours(1), 24, Now));

        Assert.Equal("host_lease.window_too_far", ex.Message);
    }

    [Fact]
    public void Confirm_RecordsThePriceSnapshotAndTheLease_AndRaisesTheFact()
    {
        var request = Pending();
        var lease = HostLeaseId.New();
        request.ClearDomainEvents();

        request.Confirm(52_500, lease, Now.AddMinutes(1));

        Assert.Equal(HallRentalStatus.Confirmed, request.Status);
        Assert.Equal(52_500, request.PriceKopecks);
        Assert.Equal(lease, request.HostLeaseId);
        var confirmed = Assert.IsType<HallRentalConfirmed>(Assert.Single(request.DomainEvents));
        Assert.Equal(52_500, confirmed.PriceKopecks);
        Assert.Equal(lease, confirmed.HostLeaseId);
    }

    [Fact]
    public void Confirm_RefusesANegativePrice_AndAnAnsweredRequest()
    {
        Assert.Equal("hall_rental.price_negative", Assert.Throws<InvalidOperationException>(() =>
            Pending().Confirm(-1, HostLeaseId.New(), Now)).Message);

        var answered = Pending();
        answered.Decline("busy", Now);
        Assert.Equal("hall_rental.not_pending", Assert.Throws<InvalidOperationException>(() =>
            answered.Confirm(1, HostLeaseId.New(), Now)).Message);
    }

    // QA, review of #7867 — a Manual request can wait for days; confirming it after the window began would give the teacher a price
    // and an active lease on the past.
    [Fact]
    public void Confirm_AfterTheWindowHasBegun_IsRefused_AndLeavesTheRequestPending()
    {
        var request = Pending();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            request.Confirm(1_000, HostLeaseId.New(), Start.AddMinutes(1)));

        Assert.Equal("hall_rental.window_in_past", ex.Message);
        Assert.Equal(HallRentalStatus.Pending, request.Status);
        Assert.Null(request.HostLeaseId);
    }

    [Fact]
    public void Decline_NeedsAReason_AndIsFinal()
    {
        var request = Pending();
        Assert.Equal("hall_rental.reason_code_required", Assert.Throws<InvalidOperationException>(() => request.Decline(" ", Now)).Message);

        request.Decline("busy", Now);

        Assert.Equal(HallRentalStatus.Declined, request.Status);
        Assert.Equal("busy", request.ReasonCode);
        Assert.Equal("hall_rental.not_pending", Assert.Throws<InvalidOperationException>(() => request.Decline("again", Now)).Message);
    }

    [Fact]
    public void Cancel_FromPending_IsAWithdrawal_NotAConfirmedCancellation()
    {
        var request = Pending();
        request.ClearDomainEvents();

        request.Cancel(RentalParty.Requester, "changed_mind", Now);

        Assert.Equal(HallRentalStatus.Cancelled, request.Status);
        Assert.Equal(RentalParty.Requester, request.CancelledBy);
        var cancelled = Assert.IsType<HallRentalCancelled>(Assert.Single(request.DomainEvents));
        Assert.False(cancelled.WasConfirmed);
        Assert.Equal(RentalParty.Requester, cancelled.By);
    }

    [Fact]
    public void Cancel_FromConfirmed_SaysSo_AndEitherPartyMayDoIt()
    {
        var request = Pending();
        request.Confirm(1_000, HostLeaseId.New(), Now);
        request.ClearDomainEvents();

        request.Cancel(RentalParty.Landlord, "hall_closed", Now);

        Assert.True(Assert.IsType<HallRentalCancelled>(Assert.Single(request.DomainEvents)).WasConfirmed);
        Assert.Equal(RentalParty.Landlord, request.CancelledBy);
    }

    [Fact]
    public void Cancel_OfAnAlreadyEndedRequest_IsRefused()
    {
        var declined = Pending();
        declined.Decline("busy", Now);
        Assert.Equal("hall_rental.already_terminal", Assert.Throws<InvalidOperationException>(() =>
            declined.Cancel(RentalParty.Requester, "x", Now)).Message);

        var cancelled = Pending();
        cancelled.Cancel(RentalParty.Requester, "x", Now);
        Assert.Equal("hall_rental.already_terminal", Assert.Throws<InvalidOperationException>(() =>
            cancelled.Cancel(RentalParty.Landlord, "y", Now)).Message);
    }

    // #12077 — a confirmed rental whose window has begun has happened: its rent is owed and its classes may have started.
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(60 * 24 * 3)]
    public void Cancel_OfAConfirmedRentalWhoseWindowHasBegun_IsRefused_AndNothingChanges(int minutesAfterStart)
    {
        var request = Pending();
        request.Confirm(1_000, HostLeaseId.New(), Now);
        request.ClearDomainEvents();
        var at = Start.AddMinutes(minutesAfterStart);

        foreach (var party in new[] { RentalParty.Landlord, RentalParty.Requester })
            Assert.Equal("hall_rental.window_started", Assert.Throws<InvalidOperationException>(() =>
                request.Cancel(party, "hall_closed", at)).Message);

        Assert.Equal(HallRentalStatus.Confirmed, request.Status);
        Assert.Null(request.CancelledAt);
        Assert.Empty(request.DomainEvents);
    }

    [Fact]
    public void Cancel_OfAConfirmedRental_AMinuteBeforeItsWindow_StillGoesThrough()
    {
        var request = Pending();
        request.Confirm(1_000, HostLeaseId.New(), Now);

        request.Cancel(RentalParty.Landlord, "hall_closed", Start.AddMinutes(-1));

        Assert.Equal(HallRentalStatus.Cancelled, request.Status);
    }

    // A Pending request is only an ask: withdrawing it after its time is harmless (nothing was confirmed, nothing is owed).
    [Fact]
    public void Cancel_OfAPendingRequestWhoseWindowHasBegun_IsAWithdrawal_AndGoesThrough()
    {
        var request = Pending();

        request.Cancel(RentalParty.Requester, "changed_mind", Start.AddMinutes(30));

        Assert.Equal(HallRentalStatus.Cancelled, request.Status);
        Assert.False(Assert.Single(request.DomainEvents.OfType<HallRentalCancelled>()).WasConfirmed);
    }

    // Strict, like TimeRange.Overlaps: abutting windows do not overlap.
    [Fact]
    public void Overlaps_IsStrict()
    {
        var request = Pending();

        Assert.True(request.Overlaps(Start.AddMinutes(30), Start.AddMinutes(120)));
        Assert.False(request.Overlaps(Start.AddMinutes(90), Start.AddMinutes(150)));
        Assert.False(request.Overlaps(Start.AddMinutes(-60), Start));
    }

    // The lease a confirmation creates: active at once (both sides agreed), for the window, in the hall, at a zero rate
    // because the window is billed once as a charge on the window (D18-C1), not per class.
    [Fact]
    public void GrantForRental_IsActiveForTheWindow_AtAZeroRate()
    {
        var lease = HostLease.GrantForRental(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), Now);

        Assert.Equal(HostLeaseStatus.Active, lease.Status);
        Assert.Equal(0, lease.RateKopecks);
        Assert.Equal(Hall, lease.HallId);
        Assert.True(lease.AuthorisesAt(Start.AddMinutes(10), Hall));
        Assert.False(lease.AuthorisesAt(Start.AddMinutes(10), Guid.NewGuid()));
        Assert.False(lease.AuthorisesAt(Start.AddMinutes(95), Hall));
        Assert.Contains(lease.DomainEvents, e => e is HostLeaseActivated);
    }

    // #11645 — the grant is not an offer: HostLeaseProposed is what tells a teacher «вам пропонують кімнату … прийняти чи відхилити», and nobody proposes anything here.
    [Fact]
    public void GrantForRental_IsNotAnOffer_ItRaisesNoProposal()
    {
        var lease = HostLease.GrantForRental(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), Now);

        Assert.DoesNotContain(lease.DomainEvents, e => e is HostLeaseProposed);
        Assert.Single(lease.DomainEvents);
    }

    // The control: a real proposal still raises it — the notification of an offer is not silenced for the others.
    [Fact]
    public void Propose_StillRaisesTheProposal()
    {
        var lease = HostLease.Propose(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), 40000, Now);

        Assert.Contains(lease.DomainEvents, e => e is HostLeaseProposed);
    }

    // #7918 — the event of a confirmed rental says its window is a rental; the same lease reached by Propose + Accept says it is not.
    [Fact]
    public void GrantForRental_MarksItsActivationAsARentalWindow()
    {
        var lease = HostLease.GrantForRental(Landlord, Teacher, Hall, Start, Start.AddMinutes(90), Now);

        var activated = Assert.Single(lease.DomainEvents.OfType<HostLeaseActivated>());
        Assert.True(activated.ForRentalWindow);
    }

    [Fact]
    public void GrantForRental_NeedsAHall()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            HostLease.GrantForRental(Landlord, Teacher, Guid.Empty, Start, Start.AddHours(1), Now));

        Assert.Equal("host_lease.hall_required", ex.Message);
    }
}
