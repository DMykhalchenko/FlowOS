using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #6236 — «Інтерес»: the session-interest signals addressed to this practitioner. The row HAS a moment (the
// requested window), unlike the lease/request cells, so it carries a clock and orders soonest-first.
public sealed class SessionInterestFeedSourceTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task Orders_NewestSentFirst_WhateverTheDates()
    {
        var sent = new DateTimeOffset(2030, 5, 1, 9, 0, 0, TimeSpan.Zero);
        var older = Row(sent.AddDays(9), requestedAt: sent);
        var newer = Row(null, requestedAt: sent.AddDays(2));

        var items = await new SessionInterestFeedSource(new FakeClient([older, newer]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        Assert.Equal([newer.Request.Id, older.Request.Id], items.Select(i => i.Id));
    }

    // D52-X63l (board FeedInterest): no clock and no date; days and part of day lead the second line.
    [Fact]
    [UkCulture]
    public async Task Row_HasNoClock_AndSaysDaysAndPartOfDay()
    {
        var row = Assert.Single(await new SessionInterestFeedSource(new FakeClient([Row(null, studioName: "Простір")]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        Assert.False(row.HasTime);
        var facts = Assert.IsAssignableFrom<IEventFeedItem>(row).ListRow!;
        Assert.Null(facts.At);
        Assert.StartsWith("вт, чт · вечір · ", facts.Detail);
        Assert.EndsWith(" · Простір", facts.Detail);
    }

    [Fact]
    [UkCulture]
    public async Task Row_NamesTheStudent_AndItsEyebrowIsTheStateNotAnEntity()
    {
        var row = Assert.Single(await new SessionInterestFeedSource(new FakeClient([Row(DateTimeOffset.UtcNow.AddDays(1), "Анна")]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        var evt = Assert.IsAssignableFrom<IEventFeedItem>(row);
        Assert.Equal("Анна", row.Title);
        Assert.Equal("Очікує вашої відповіді", evt.StudioName);
        // The eyebrow is a status word — it must not drive the accent letter (#4046 / DEC-081).
        Assert.False(evt.StudioNameIsEntityName);
        Assert.False(evt.HasDiscipline);
    }

    [Fact]
    [UkCulture]
    public async Task Row_WithoutAResolvedName_NamesSomething_NeverAnActorId()
    {
        var row = Assert.Single(await new SessionInterestFeedSource(new FakeClient([Row(DateTimeOffset.UtcNow.AddDays(1), studentName: null)]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        Assert.Equal("Учень", row.Title);
        Assert.DoesNotContain(row.Id.ToString(), row.Title);
    }

    [Fact]
    public async Task Row_DetailLineIsTheNote_AndAbsentWhenTheStudentLeftNone()
    {
        var withNote = Row(DateTimeOffset.UtcNow.AddDays(1), note: "Зранку зручніше", requestedAt: new DateTimeOffset(2030, 5, 2, 9, 0, 0, TimeSpan.Zero));
        var without = Row(DateTimeOffset.UtcNow.AddDays(2), note: "   ", requestedAt: new DateTimeOffset(2030, 5, 1, 9, 0, 0, TimeSpan.Zero));

        var items = await new SessionInterestFeedSource(new FakeClient([withNote, without]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        Assert.Equal("Зранку зручніше", ((IEventFeedItem)items[0]).Location);
        Assert.Null(((IEventFeedItem)items[1]).Location);
    }

    [Fact]
    public async Task AnEmptyInbox_IsAnEmptyCell()
    {
        var items = await new SessionInterestFeedSource(new FakeClient([]), Studio).GetAsync(Actor, CancellationToken.None);

        Assert.Empty(items);
    }

    // ---- #6237: the student's own list --------------------------------------------------------------------

    [Fact]
    public async Task Student_OrdersNewestSentFirst_NotByWindow()
    {
        var sentFirst = Row(DateTimeOffset.UtcNow.AddDays(1), requestedAt: DateTimeOffset.UtcNow.AddDays(-3));
        var sentLast = Row(DateTimeOffset.UtcNow.AddDays(9), requestedAt: DateTimeOffset.UtcNow.AddHours(-1));

        var items = await new StudentSessionInterestFeedSource(new FakeClient([sentFirst, sentLast]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        Assert.Equal([sentLast.Request.Id, sentFirst.Request.Id], items.Select(i => i.Id));
    }

    [Fact]
    [UkCulture]
    public async Task Student_RowNamesThePractitioner_AndTheEyebrowIsTheStatusInWords()
    {
        var row = Assert.Single(await new StudentSessionInterestFeedSource(
                new FakeClient([Row(DateTimeOffset.UtcNow.AddDays(1), practitionerName: "Купава Галаціон")]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        var evt = Assert.IsAssignableFrom<IEventFeedItem>(row);
        Assert.Equal("Купава Галаціон", row.Title);
        Assert.Equal("Очікує відповіді", evt.StudioName);
    }

    // All five states carry a word — status is never colour alone (component-canon §1) — and the words differ,
    // so the reader can tell an answer from a wait.
    [Theory]
    [InlineData(RequestStatus.Open, "Очікує відповіді")]
    [InlineData(RequestStatus.Acknowledged, "Підтверджено")]
    [InlineData(RequestStatus.Declined, "Відхилено")]
    [InlineData(RequestStatus.Withdrawn, "Скасовано")]
    [InlineData(RequestStatus.Expired, "Термін минув")]
    [UkCulture]
    public async Task Student_EveryStatusIsAWord(RequestStatus status, string word)
    {
        var row = Assert.Single(await new StudentSessionInterestFeedSource(
                new FakeClient([Row(DateTimeOffset.UtcNow.AddDays(1), status: status)]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        Assert.Equal(word, ((IEventFeedItem)row).StudioName);
    }

    [Fact]
    [UkCulture]
    public async Task Student_APractitionerWithNoProfile_ReadsAsALabel_NeverAnId()
    {
        var row = Assert.Single(await new StudentSessionInterestFeedSource(
                new FakeClient([Row(DateTimeOffset.UtcNow.AddDays(1), practitionerName: null)]), Studio)
            .GetAsync(Actor, CancellationToken.None));

        Assert.Equal("Практик", row.Title);
    }

    private static SessionInterestInboxRow Row(
        DateTimeOffset? window, string? studentName = "Анна", string? note = null, string? studioName = null,
        DateTimeOffset? requestedAt = null, RequestStatus status = RequestStatus.Open, string? practitionerName = "Практик Один") =>
        new(new SessionInterestRequestDto(
                Guid.NewGuid(), PlatformActorId.New(), Actor, window, SessionInterestRequest.DefaultFormat, note,
                StudioHintId: null, status, requestedAt ?? DateTimeOffset.UtcNow.AddHours(-1), ResolvedAtUtc: null,
                When: new SeekWhen(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null)),
            studentName, studioName, practitionerName);

    private sealed class FakeClient(IReadOnlyList<SessionInterestInboxRow> rows) : ISessionInterestClient
    {
        public Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken)
            => Task.FromResult(rows);

        public Task<SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt, SessionFormat format, string? note,
            TenantId? studioHint, string? discipline, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(rows);

        public Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task LinkSessionAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
