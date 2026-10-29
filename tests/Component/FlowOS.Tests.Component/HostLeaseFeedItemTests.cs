using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #4646 — the landlord's row. Mirror of LeasedHallFeedItemTests: same defect class, opposite end of the
// same aggregate (the studio reading whom it offered a hall to, rather than the grantee reading whose
// venue offered it one).
public sealed class HostLeaseFeedItemTests
{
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
        IEventFeedItem row = new HostLeaseFeedItem(
            Lease("Proposed") with { EffectiveFromUtc = from, EffectiveToUtc = toExclusive },
            DateTimeOffset.UtcNow,
            StudioClock);

        Assert.Contains("01.09.2026 – 30.09.2026", row.Location);
    }

    [Fact]
    public void DetailLine_CarriesScopeWindowAndRate()
    {
        IEventFeedItem row = Item("Proposed");

        Assert.Contains("Great hall", row.Location);
        Assert.Equal(2, row.Location!.Count(c => c == '·'));
    }

    // #9033 — the FeedHostLeasesCreated board draws a lease as the shared list row, not the old card.
    [Fact]
    public void ListRow_GranteeIsTheName_ScopeWindowRateAreTheDetail_AndTheStateIsTheWordOnTheRight()
    {
        IEventFeedItem row = Item("Proposed");

        var facts = Assert.IsType<ListRowFacts>(row.ListRow);
        Assert.Equal("Демо Викладач", facts.Name);
        Assert.Equal(row.Location, facts.Detail);
        Assert.Equal(row.StudioName, facts.Amount);
        Assert.Null(facts.Action);
    }

    private static readonly StudioTime StudioClock = new(new ConfigurationBuilder().Build());

    private static HostLeaseFeedItem Item(string status) => new(Lease(status), DateTimeOffset.UtcNow, StudioClock);

    private static HostLeaseDto Lease(string status)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
            Guid.NewGuid(), Guid.NewGuid(), StudioName: "Sakura Yoga Studio", GranteeActorId: Guid.NewGuid(),
            GranteeDisplayName: "Демо Викладач", HallId: Guid.NewGuid(), HallName: "Great hall",
            EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
            RateKopecks: 60000, Status: status, ProposedAt: now,
            AcceptedAt: status == "Active" ? now : null,
            TerminatedAt: status is "Declined" or "Withdrawn" or "Ended" ? now : null,
            EndReasonCode: null);
    }
}
