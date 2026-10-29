using System.Globalization;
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

    // #6327 / #9033 — the window's last day reads on the STUDIO's clock, not the host process's. The end is chosen so the two zones disagree
    // on the date (22:29:59Z is already 1 October in Kyiv, still 30 September in UTC — what every deployed container runs): a fixture whose
    // zones agree cannot tell the two apart.
    [Fact]
    public void DetailLine_UntilReadsOnTheStudioClock_NotTheHostProcessClock()
    {
        var toExclusive = new DateTimeOffset(2026, 9, 30, 22, 30, 0, TimeSpan.Zero);
        IEventFeedItem row = new LeasedHallFeedItem(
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
        IEventFeedItem sameYear = new LeasedHallFeedItem(lease, new DateTimeOffset(2026, 10, 29, 9, 0, 0, TimeSpan.Zero), StudioClock);
        IEventFeedItem nextYear = new LeasedHallFeedItem(lease, new DateTimeOffset(2025, 10, 29, 9, 0, 0, TimeSpan.Zero), StudioClock);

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
