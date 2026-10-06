using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #5655 — «Запити» carries the requests this practitioner SENT and nobody has answered: BOTH facts, not
// just the status. The cell's one dock key is «Скасувати пропозицію», and only the request's own initiator
// may take it back (StudioCollaboration.Withdraw → RequireInitiator, DEC-129) — so a studio-sent
// invitation in the cell would be a key offered and then refused.
public sealed class CollaborationRequestsFeedSourceTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    // The studio's zone, not the server's (#3058) — the row renders a bare date, so the frame decides
    // which DAY it claims the request was sent on.
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task Carries_OnlyInvitedRequests_ThisPractitionerSent()
    {
        var mine = Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, "Синтез");
        var theirs = Row(CollaborationStatus.Invited, CollaborationPartyRole.Studio, "Тиша");
        var accepted = Row(CollaborationStatus.Active, CollaborationPartyRole.Practitioner, "Потік");
        var withdrawn = Row(CollaborationStatus.Withdrawn, CollaborationPartyRole.Practitioner, "Корінь");
        // A row written before #5544 recorded the direction at all — Unknown is not Practitioner, and a
        // request whose initiator cannot be named is not one this cell may offer to withdraw.
        var legacy = Row(CollaborationStatus.Invited, CollaborationPartyRole.Unknown, "Спадок");

        var items = await new CollaborationRequestsFeedSource(
            new FakeCollaborationClient([mine, theirs, accepted, withdrawn, legacy]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        var item = Assert.IsType<CollaborationRequestFeedItem>(Assert.Single(items));
        Assert.Equal(mine.Id, item.Request.Id);
    }

    [Fact]
    public async Task Orders_NewestSentFirst()
    {
        var older = Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, "Старіша",
            invitedAt: DateTimeOffset.UtcNow.AddDays(-9));
        var newer = Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, "Новіша",
            invitedAt: DateTimeOffset.UtcNow.AddDays(-1));

        var items = await new CollaborationRequestsFeedSource(new FakeCollaborationClient([older, newer]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        Assert.Equal([newer.Id, older.Id], items.Select(i => i.Id));
    }

    [Fact]
    [UkCulture]
    public async Task Row_HasNoClock_AndWritesTheSentDateIntoItsDetailLine()
    {
        var sent = new DateTimeOffset(2026, 9, 14, 8, 0, 0, TimeSpan.Zero);
        var items = await new CollaborationRequestsFeedSource(
            new FakeCollaborationClient([Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, "Синтез", sent)]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        var row = Assert.Single(items);
        // A request has no start and no end — only the instant it was sent — so the drum must render no
        // clock for it (the «Оренда»/«Види абонементів» shape).
        Assert.False(row.HasTime);
        Assert.Equal("Синтез", row.Title);
        // The DAY is what is asserted, never the month's name: the line is formatted in the CURRENT
        // culture, so pinning «вересня» would be a test of the runner's locale. 08:00Z on the 14th is
        // 11:00 in Kyiv — the same day here, which is what makes the control below the real assertion:
        // an instant that falls on a DIFFERENT day in the two frames.
        Assert.StartsWith("Запит надіслано 14 ", row.Location);

        // 21:30Z on the 14th is 00:30 on the 15th in Kyiv. Read in the server's zone it would say the
        // 14th — a day early, with no time beside it for the reader to recover the right one from.
        var lateRows = await new CollaborationRequestsFeedSource(
            new FakeCollaborationClient([Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, "Синтез",
                new DateTimeOffset(2026, 9, 14, 21, 30, 0, TimeSpan.Zero))]), Studio)
            .GetAsync(Actor, CancellationToken.None);
        Assert.StartsWith("Запит надіслано 15 ", Assert.Single(lateRows).Location);
    }

    [Fact]
    [UkCulture]
    public async Task Row_WithoutAResolvedStudioName_NamesSomething_NeverAGuid()
    {
        var items = await new CollaborationRequestsFeedSource(
            new FakeCollaborationClient([Row(CollaborationStatus.Invited, CollaborationPartyRole.Practitioner, tenantName: null)]), Studio)
            .GetAsync(Actor, CancellationToken.None);

        var row = Assert.Single(items);
        Assert.Equal("Простір", row.Title);
        Assert.DoesNotContain(row.Id.ToString(), row.Title);
    }

    private static CollaborationDto Row(
        CollaborationStatus status, CollaborationPartyRole initiatedBy, string? tenantName = "Синтез",
        DateTimeOffset? invitedAt = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Actor.Value, Guid.NewGuid(), status.ToString(), PorukaGranted: false,
            TenantName: tenantName, TenantSlug: "studio", InitiatedBy: initiatedBy,
            InvitedAt: invitedAt ?? DateTimeOffset.UtcNow.AddDays(-2));

    private sealed class FakeCollaborationClient(IReadOnlyList<CollaborationDto> rows) : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(rows);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy,
            CancellationToken cancellationToken, Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(
            CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
