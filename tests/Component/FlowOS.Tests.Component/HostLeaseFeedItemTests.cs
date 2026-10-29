using System.Globalization;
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
    // #6327 / #9033 — the window's last day reads on the STUDIO's clock, not the host process's. The end is chosen so the two zones disagree
    // on the date (22:29:59Z is already 1 October in Kyiv, still 30 September in UTC — what every deployed container runs): a fixture whose
    // zones agree cannot tell the two apart.
    [Fact]
    public void DetailLine_UntilReadsOnTheStudioClock_NotTheHostProcessClock()
    {
        var toExclusive = new DateTimeOffset(2026, 9, 30, 22, 30, 0, TimeSpan.Zero);
        IEventFeedItem row = new HostLeaseFeedItem(
            Lease("Proposed") with { EffectiveToUtc = toExclusive },
            new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero),
            StudioClock);

        Assert.Contains("до 1 жовтня", InUkrainian(() => row.Location));
    }

    // #9033 — the boards write «до 31 грудня» and add the year only when it is not the current one.
    [Fact]
    public void DetailLine_UntilCarriesTheYear_OnlyWhenItIsNotTheCurrentOne()
    {
        var lease = Lease("Active") with { EffectiveToUtc = new DateTimeOffset(2026, 12, 31, 22, 0, 0, TimeSpan.Zero) };
        IEventFeedItem sameYear = new HostLeaseFeedItem(lease, new DateTimeOffset(2026, 10, 29, 9, 0, 0, TimeSpan.Zero), StudioClock);
        IEventFeedItem nextYear = new HostLeaseFeedItem(lease, new DateTimeOffset(2025, 10, 29, 9, 0, 0, TimeSpan.Zero), StudioClock);

        Assert.Contains("до 31 грудня ·", InUkrainian(() => sameYear.Location));
        Assert.Contains("до 31 грудня 2026 ·", InUkrainian(() => nextYear.Location));
    }

    private static string? InUkrainian(Func<string?> read)
    {
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("uk-UA");
            return read();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
        }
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
