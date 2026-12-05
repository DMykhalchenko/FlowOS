// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #12147 layer 15 — what one person is told, and how often (D52-X63q).
public sealed class SeekNoticePlanTests
{
    private static readonly DateTimeOffset Sent = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Sent.AddDays(2);

    private static readonly SessionInterestRequest Request = SessionInterestRequest.Seek(
        PlatformActorId.New(), practitioner: null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null),
        SessionFormat.Online, note: null, studioHint: null, Sent, "Yin");

    private static SeekCandidate Candidate(Guid? offer = null, int week = 0, DateTimeOffset? offeredAt = null)
    {
        var slot = Guid.NewGuid();
        return new SeekCandidate(
            offer ?? slot, offeredAt ?? Sent.AddDays(1), slot, Now.AddDays(1 + 7 * week),
            new OfferedClass(Guid.NewGuid(), null, "Yin", SessionFormat.Online, null, DayOfWeek.Tuesday, PartsOfDay.Evening));
    }

    private static IReadOnlyList<SeekNoticeItem> Plan(
        IReadOnlyList<SeekCandidate> candidates, IReadOnlySet<Guid>? told = null, DateTimeOffset? last = null, DateTimeOffset? now = null) =>
        SeekNoticePlan.For([Request], candidates, told ?? new HashSet<Guid>(), last, now ?? Now);

    [Fact]
    public void ASeries_IsOneClass_AtItsNearestDate()
    {
        var series = Guid.NewGuid();
        var far = Candidate(series, week: 1);
        var near = Candidate(series);

        var item = Assert.Single(Plan([far, near]));

        Assert.Equal(near.SlotId, item.SlotId);
        Assert.Equal(Request.Id, item.Request);
    }

    [Fact]
    public void NoMoreThanThreeClasses() =>
        Assert.Equal(3, Plan([Candidate(), Candidate(), Candidate(), Candidate()]).Count);

    [Fact]
    public void WithinSevenDaysOfTheLastNotice_NothingIsSent()
    {
        Assert.Empty(Plan([Candidate()], last: Now.AddDays(-6)));
        Assert.Single(Plan([Candidate()], last: Now.AddDays(-7)));
    }

    [Fact]
    public void AClassAlreadyTold_OrOfferedBeforeTheRequest_IsNotNews()
    {
        var candidate = Candidate();

        Assert.Empty(Plan([candidate], told: new HashSet<Guid> { candidate.Offer }));
        Assert.Empty(Plan([Candidate(offeredAt: Sent.AddDays(-1))]));
        Assert.Single(Plan([candidate]));
    }

    [Fact]
    public void ARequestPastItsThirtyDays_IsToldNothing() =>
        Assert.Empty(Plan([Candidate()], now: Sent + SessionInterestRequest.ExpiresAfter));
}
