using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// #5571 — HostLeaseDto.AuthorisesAt is a Web-layer MIRROR of HostLease.AuthorisesAt (Leasing domain),
// kept only because a UI prediction (CreateSlotPage's free-class/no-rail note) has no aggregate to ask,
// only the DTO GetForGranteeAsync returns. These cases are the domain's own test
// (HostLeaseTests.ALiveLease_AuthorisesOnlyItsHallDuringItsWindow) transcribed against the DTO, so the
// two copies cannot drift on the boundary that is easiest to get backwards: a lease's own last live
// second (`nowUtc < EffectiveToUtc`, exclusive — expiry is a read, never a stored transition, DEC-098).
public sealed class HostLeaseDtoTests
{
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private static HostLeaseDto Active(Guid? hallId = null) => new(
        Guid.NewGuid(), Guid.NewGuid(), string.Empty, Guid.NewGuid(), string.Empty, hallId, null,
        From, To, 0, "Active", From.AddDays(-1), From.AddDays(-1), null, null);

    [Fact]
    public void ALiveLease_AuthorisesOnlyItsHallDuringItsWindow()
    {
        var lease = Active(Hall);

        Assert.True(lease.AuthorisesAt(From, Hall));
        Assert.False(lease.AuthorisesAt(From, Guid.NewGuid()));
        Assert.False(lease.AuthorisesAt(From.AddSeconds(-1), Hall));
        // The end is exclusive: at EffectiveToUtc the grant is over — the exact instant #5571's own
        // review caught this DTO copy getting backwards (`<=` instead of `<`).
        Assert.False(lease.AuthorisesAt(To, Hall));
        Assert.True(lease.AuthorisesAt(To.AddSeconds(-1), Hall));
    }

    // Null hall = the whole studio, which is the point of scoping being optional — a lease over the
    // whole venue must authorise a create in any of its halls.
    [Fact]
    public void ALeaseWithNoHall_AuthorisesEveryHall()
    {
        var lease = Active(hallId: null);

        Assert.True(lease.AuthorisesAt(From, Guid.NewGuid()));
        Assert.True(lease.AuthorisesAt(From, null));
    }

    [Theory]
    [InlineData("Proposed")]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    [InlineData("Ended")]
    public void ANonActiveLease_AuthorisesNothing_EvenInsideItsWindow(string status)
    {
        var lease = Active(Hall) with { Status = status };

        Assert.False(lease.AuthorisesAt(From, Hall));
    }
}
