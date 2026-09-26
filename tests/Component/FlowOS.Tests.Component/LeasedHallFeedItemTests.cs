using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #5953 — the grantee's row. It is not HostLeaseFeedItem with a different caller: the SUBJECT is inverted
// (the studio, not the practitioner), and the DTO only populates the half the asking side needs — so a row
// that named the grantee here would print the fallback label on every row of the cell.
public sealed class LeasedHallFeedItemTests
{
    [Fact]
    public void Title_NamesTheStudio()
    {
        IFeedItem row = Item("Proposed");

        Assert.Equal("Sakura Yoga Studio", row.Title);
    }

    [Fact]
    public void Title_FallsBackToALabel_NeverToAnEmptyRow()
    {
        IFeedItem row = new LeasedHallFeedItem(Lease("Proposed") with { StudioName = string.Empty }, DateTimeOffset.UtcNow, StudioClock);

        Assert.False(string.IsNullOrWhiteSpace(row.Title));
    }

    // The row carries no face, unlike «Оренда»'s (#5698): its subject is a STUDIO, and borrowing the
    // reader's own avatar would make every row here wear the face of the person looking at it.
    [Fact]
    public void NoFace_AndNoClock()
    {
        IEventFeedItem row = Item("Active");

        Assert.Null(row.InstructorPhotoUrl);
        Assert.False(((IFeedItem)row).HasTime);
    }

    // #4046 / DEC-081 — the eyebrow is the lease's STATE, so it must not feed the accent letter: every row
    // in the cell would otherwise wear the same one.
    [Fact]
    public void Eyebrow_IsTheState_AndIsNotAnEntityName()
    {
        IEventFeedItem row = Item("Proposed");

        Assert.False(row.StudioNameIsEntityName);
        Assert.False(string.IsNullOrWhiteSpace(row.StudioName));
    }

    [Theory]
    [InlineData("Proposed", true, false)]
    [InlineData("Active", false, true)]
    [InlineData("Declined", false, false)]
    [InlineData("Withdrawn", false, false)]
    [InlineData("Ended", false, false)]
    public void AttentionAndLiveness_MatchTheStatus(string status, bool needsAttention, bool isLive)
    {
        var row = Item(status);

        Assert.Equal(needsAttention, row.NeedsAttention);
        Assert.Equal(isLive, row.IsLive);
    }

    // The detail line is where a lease's terms go, since the row has no clock to carry them: scope, window
    // and rate, in that order — the same composition «Оренда» uses, from the same formatter.
    [Fact]
    public void DetailLine_CarriesScopeWindowAndRate()
    {
        IEventFeedItem row = Item("Proposed");

        Assert.Contains("Great hall", row.Location);
        Assert.Equal(2, row.Location!.Count(c => c == '·'));
    }

    // #6327 — the window must read on the STUDIO's clock, not the host process's. Built as the studio's
    // midnight expressed in UTC (Kyiv is +3 in September, so 21:00Z the previous day), NOT from
    // DateTimeKind.Local: a row built with `.LocalDateTime` renders this correctly on a developer machine
    // in Kyiv and one day EARLY on every deployed container, which runs UTC — a fixture built from local
    // midnight cannot tell the two apart.
    [Fact]
    public void DetailLine_WindowReadsOnTheStudioClock_NotTheHostProcessClock()
    {
        var from = new DateTimeOffset(2026, 8, 31, 21, 0, 0, TimeSpan.Zero);
        var toExclusive = new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero);
        IEventFeedItem row = new LeasedHallFeedItem(
            Lease("Proposed") with { EffectiveFromUtc = from, EffectiveToUtc = toExclusive },
            DateTimeOffset.UtcNow,
            StudioClock);

        Assert.Contains("01.09.2026 – 30.09.2026", row.Location);
    }

    private static readonly StudioTime StudioClock = new(new ConfigurationBuilder().Build());

    private static LeasedHallFeedItem Item(string status) => new(Lease(status), DateTimeOffset.UtcNow, StudioClock);

    private static HostLeaseDto Lease(string status)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
            Guid.NewGuid(), Guid.NewGuid(), "Sakura Yoga Studio", GranteeActorId: Guid.NewGuid(),
            GranteeDisplayName: string.Empty, HallId: Guid.NewGuid(), HallName: "Great hall",
            EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
            RateKopecks: 60000, Status: status, ProposedAt: now,
            AcceptedAt: status == "Active" ? now : null,
            TerminatedAt: status is "Declined" or "Withdrawn" or "Ended" ? now : null,
            EndReasonCode: null);
    }
}
