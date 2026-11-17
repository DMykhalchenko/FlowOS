using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// #4626 / DEC-098. Two things carry the design and are worth pinning above the rest: the studio can only
// PROPOSE (consent runs one way, DEC-032), and expiry is a READ rather than a state anything writes.
public sealed class HostLeaseTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    // `hallId` is NOT defaulted through a `?? Hall` coalesce: null is a meaningful value here (every hall),
    // and a helper that silently turned it back into Hall made the whole-venue test pass for the wrong
    // reason — it was asserting a hall-scoped lease against a random hall id and getting false.
    private static HostLease Propose(long rateKopecks = 50_000) =>
        ProposeFor(Hall, rateKopecks);

    private static HostLease ProposeFor(Guid? hallId, long rateKopecks = 50_000) =>
        HostLease.Propose(Studio, Teacher, hallId, From, To, rateKopecks, Now);

    [Fact]
    public void Propose_StartsProposed_AndCarriesTheWholeGrant()
    {
        var lease = Propose();

        Assert.Equal(HostLeaseStatus.Proposed, lease.Status);
        Assert.Equal(Studio, lease.TenantId);
        Assert.Equal(Teacher, lease.GranteeActorId);
        Assert.Equal(Hall, lease.HallId);
        Assert.Equal(50_000, lease.RateKopecks);
        Assert.Null(lease.AcceptedAt);
        Assert.IsType<HostLeaseProposed>(Assert.Single(lease.DomainEvents));
    }

    // A proposal is not a grant: nothing authorises anything until the practitioner answers.
    [Fact]
    public void AProposedLease_AuthorisesNothing()
    {
        Assert.False(Propose().AuthorisesAt(Now, Hall));
    }

    [Fact]
    public void Accept_ActivatesAndRaisesTheEventTheProjectionReads()
    {
        var lease = Propose();
        lease.ClearDomainEvents();

        lease.Accept(Now);

        Assert.Equal(HostLeaseStatus.Active, lease.Status);
        Assert.Equal(Now, lease.AcceptedAt);
        var activated = Assert.IsType<HostLeaseActivated>(Assert.Single(lease.DomainEvents));
        Assert.Equal(Hall, activated.HallId);
        Assert.Equal(From, activated.EffectiveFromUtc);
        Assert.Equal(To, activated.EffectiveToUtc);
        Assert.Equal(50_000, activated.RateKopecks);
    }

    // #7918 — a standing grant is not a rental window: its event must not claim the hours of the hall.
    [Fact]
    public void Accept_DoesNotMarkTheActivationAsARentalWindow()
    {
        var lease = Propose();
        lease.ClearDomainEvents();

        lease.Accept(Now);

        Assert.False(Assert.IsType<HostLeaseActivated>(Assert.Single(lease.DomainEvents)).ForRentalWindow);
    }

    [Fact]
    public void AnActiveLease_AuthorisesItsOwnHall_InsideItsWindow()
    {
        var lease = Propose();
        lease.Accept(Now);

        Assert.True(lease.AuthorisesAt(Now, Hall));
        Assert.False(lease.AuthorisesAt(Now, Guid.NewGuid()));
        Assert.False(lease.AuthorisesAt(From.AddSeconds(-1), Hall));
        // The end is exclusive: at EffectiveToUtc the grant is over.
        Assert.False(lease.AuthorisesAt(To, Hall));
        Assert.True(lease.AuthorisesAt(To.AddSeconds(-1), Hall));
    }

    // #6793 — "live" is the question a public page asks (does this teacher rent here NOW), without a hall.
    [Fact]
    public void IsLiveAt_IsActivePlusTheClock_AndEveryOtherStatusIsNeverLive()
    {
        var active = Propose();
        active.Accept(Now);
        Assert.True(active.IsLiveAt(Now));
        Assert.False(active.IsLiveAt(From.AddSeconds(-1)));
        Assert.False(active.IsLiveAt(To));

        Assert.False(Propose().IsLiveAt(Now));

        var ended = Propose();
        ended.Accept(Now);
        ended.End("test", Now);
        Assert.False(ended.IsLiveAt(Now));
    }

    // Null hall = the whole venue, which is the point of scoping being optional.
    [Fact]
    public void ALeaseWithNoHall_AuthorisesEveryHall()
    {
        var lease = ProposeFor(hallId: null);
        lease.Accept(Now);

        Assert.True(lease.AuthorisesAt(Now, Guid.NewGuid()));
        Assert.True(lease.AuthorisesAt(Now, null));
    }

    // Expiry is a reading, not a write — the aggregate stays Active past its window and simply stops
    // authorising. Storing Expired would need a job that can disagree with the clock (DEC-098).
    [Fact]
    public void AnExpiredLease_IsStillActive_AndAuthorisesNothing()
    {
        var lease = Propose();
        lease.Accept(Now);

        Assert.Equal(HostLeaseStatus.Active, lease.Status);
        Assert.False(lease.AuthorisesAt(To.AddDays(1), Hall));
    }

    [Fact]
    public void Decline_AndWithdraw_AreTerminalAndAuthoriseNothing()
    {
        var declined = Propose();
        declined.Decline(Now);
        Assert.Equal(HostLeaseStatus.Declined, declined.Status);
        Assert.False(declined.AuthorisesAt(Now, Hall));

        var withdrawn = Propose();
        withdrawn.Withdraw(Now);
        Assert.Equal(HostLeaseStatus.Withdrawn, withdrawn.Status);
        Assert.False(withdrawn.AuthorisesAt(Now, Hall));
    }

    [Fact]
    public void End_RecordsTheReason_AndStopsAuthorising()
    {
        var lease = Propose();
        lease.Accept(Now);
        lease.ClearDomainEvents();

        lease.End("venue_closed", Now.AddDays(1));

        Assert.Equal(HostLeaseStatus.Ended, lease.Status);
        Assert.Equal("venue_closed", lease.EndReasonCode);
        Assert.False(lease.AuthorisesAt(Now.AddDays(2), Hall));
        Assert.IsType<HostLeaseEnded>(Assert.Single(lease.DomainEvents));
    }

    [Fact]
    public void AProposalCanBeEndedOutright_WithoutBeingAnswered()
    {
        var lease = Propose();

        lease.End("no_longer_needed", Now);

        Assert.Equal(HostLeaseStatus.Ended, lease.Status);
    }

    [Fact]
    public void EveryConsentTransition_OnlyWorksOnce_AndOnlyFromProposed()
    {
        foreach (var answer in new Action<HostLease>[]
                 {
                     l => l.Accept(Now),
                     l => l.Decline(Now),
                     l => l.Withdraw(Now),
                 })
        {
            var lease = Propose();
            answer(lease);

            Assert.Equal("host_lease.not_proposed",
                Assert.Throws<InvalidOperationException>(() => lease.Accept(Now)).Message);
            Assert.Equal("host_lease.not_proposed",
                Assert.Throws<InvalidOperationException>(() => lease.Decline(Now)).Message);
            Assert.Equal("host_lease.not_proposed",
                Assert.Throws<InvalidOperationException>(() => lease.Withdraw(Now)).Message);
        }
    }

    [Fact]
    public void End_Refuses_OnALeaseAlreadyTerminal()
    {
        var lease = Propose();
        lease.Decline(Now);

        Assert.Equal("host_lease.already_terminal",
            Assert.Throws<InvalidOperationException>(() => lease.End("whatever", Now)).Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void End_Refuses_WithoutAReasonCode(string reasonCode)
    {
        Assert.Equal("host_lease.reason_code_required",
            Assert.Throws<InvalidOperationException>(() => Propose().End(reasonCode, Now)).Message);
    }

    [Fact]
    public void Propose_Refuses_AnInvalidWindow()
    {
        Assert.Equal("host_lease.invalid_window",
            Assert.Throws<InvalidOperationException>(() =>
                HostLease.Propose(Studio, Teacher, Hall, To, From, 50_000, Now)).Message);

        Assert.Equal("host_lease.invalid_window",
            Assert.Throws<InvalidOperationException>(() =>
                HostLease.Propose(Studio, Teacher, Hall, From, From, 50_000, Now)).Message);
    }

    // #6843 — «past» is read on the STUDIO calendar day. Kyiv is UTC+3 in September: Now (08:00Z) is 11:00
    // on 1 September there, so «from today» is 31 Aug 21:00Z — already behind Now as an instant.
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    private static readonly DateTimeOffset KyivStartOfToday = new(2026, 8, 31, 21, 0, 0, TimeSpan.Zero);

    private static string RefusalFor(DateTimeOffset from, DateTimeOffset to) =>
        Assert.Throws<InvalidOperationException>(() =>
            HostLease.Propose(Studio, Teacher, Hall, from, to, 50_000, Now, Kyiv)).Message;

    [Fact]
    public void Propose_AcceptsAWindowStartingToday_EvenThoughItsStartIsBehindNow()
    {
        var lease = HostLease.Propose(Studio, Teacher, Hall, KyivStartOfToday, KyivStartOfToday.AddDays(1), 50_000, Now, Kyiv);

        Assert.Equal(KyivStartOfToday, lease.EffectiveFromUtc);
        Assert.Equal(Studio, lease.TenantId);
    }

    [Fact]
    public void Propose_Refuses_AWindowStartingBeforeToday()
    {
        Assert.Equal("host_lease.window_in_past", RefusalFor(KyivStartOfToday.AddSeconds(-1), KyivStartOfToday.AddDays(3)));
    }

    [Fact]
    public void Propose_Refuses_AWindowThatEndsInThePast()
    {
        Assert.Equal("host_lease.window_in_past", RefusalFor(KyivStartOfToday, Now));
    }

    [Fact]
    public void Propose_AcceptsTheLastDayOfTheSixMonthHorizon_AndRefusesTheNext()
    {
        // 1 Sep 2026 + 6 months = 1 Mar 2027; the window is end-exclusive at the start of 2 Mar (UTC+2 in winter).
        var lastAllowedEnd = new DateTimeOffset(2027, 3, 1, 22, 0, 0, TimeSpan.Zero);

        Assert.Equal(lastAllowedEnd, HostLease.Propose(Studio, Teacher, Hall, KyivStartOfToday, lastAllowedEnd, 0, Now, Kyiv).EffectiveToUtc);
        Assert.Equal("host_lease.window_too_far", RefusalFor(KyivStartOfToday, lastAllowedEnd.AddSeconds(1)));
    }

    [Fact]
    public void Propose_Refuses_AnEmptyGrantee_AndANegativeRate()
    {
        Assert.Equal("host_lease.grantee_required",
            Assert.Throws<InvalidOperationException>(() =>
                HostLease.Propose(Studio, default, Hall, From, To, 50_000, Now)).Message);

        Assert.Equal("host_lease.rate_negative",
            Assert.Throws<InvalidOperationException>(() => Propose(rateKopecks: -1)).Message);
    }

    // Zero is a FREE lease, not a broken one — the venue is hosting at no charge. Distinct from a waived
    // RentCharge, which forgives a real debt and keeps the amount visible.
    [Fact]
    public void ARateOfZero_IsLegal_AndMeansHostedFree()
    {
        var lease = Propose(rateKopecks: 0);

        Assert.Equal(0, lease.RateKopecks);
    }

    [Fact]
    public void Status_HasExactlyTheFiveDecidedStates_WithFixedNumbers()
    {
        Assert.Equal(0, (int)HostLeaseStatus.Proposed);
        Assert.Equal(1, (int)HostLeaseStatus.Active);
        Assert.Equal(2, (int)HostLeaseStatus.Declined);
        Assert.Equal(3, (int)HostLeaseStatus.Withdrawn);
        Assert.Equal(4, (int)HostLeaseStatus.Ended);
        Assert.Equal(5, Enum.GetValues<HostLeaseStatus>().Length);
        // Paused is deliberately absent: a lease already has a natural end, so suspending it early has
        // the same effect as ending it (DEC-098).
        Assert.DoesNotContain("Paused", Enum.GetNames<HostLeaseStatus>());
    }
}
