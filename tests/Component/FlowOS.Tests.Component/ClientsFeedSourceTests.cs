using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #2540 — «Клієнти», the folded /admin/crm screen (which showed nothing until you typed a search). The
// cell exists only because the aggregate finally has a time: `RelationshipStartedAt` (#2542).
public sealed class ClientsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // The whole point of the fold: the roster is READ, not interrogated. No search term, and rows appear.
    [Fact]
    public async Task GetAsync_ReturnsWhoJoined_WithoutBeingAskedForASearchTerm()
    {
        var source = Source(Client("Daria", "Koval", joined: Now.AddDays(-3)));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("Daria Koval", item.Title);
    }

    // The row's time IS the relationship's beginning — the axis the aggregate did not have before #2542.
    [Fact]
    public async Task GetAsync_TheRowSitsAtTheMomentTheRelationshipBegan()
    {
        var joined = Now.AddDays(-40);

        var item = Assert.Single(await Source(Client("Daria", "Koval", joined: joined))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal(joined, item.FeedTime);
    }

    // Status MARKS the row; it never selects which rows exist — an inactive client is still a client.
    [Fact]
    public async Task GetAsync_CarriesInactiveClientsToo_AndSaysWhichTheyAre()
    {
        var source = Source(
            Client("A", "Active", joined: Now.AddDays(-2), status: "Active"),
            Client("B", "Gone", joined: Now.AddDays(-9), status: "Inactive"));

        var items = await source.GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None);

        Assert.Equal(2, items.Count);
        Assert.Contains(items, i => i.StudioName.Contains("Inactive", StringComparison.OrdinalIgnoreCase));
    }

    // #8286 — the sub-tabs count the WHOLE roster, so the cell ignores the window it is asked for: a client who joined
    // years ago, or who was deactivated or blocked in CRM, is a row like any other (it is found under «Усі»).
    [Fact]
    public async Task GetAsync_ReadsTheWholeRoster_WhateverTheWindowAndStatus()
    {
        var source = Source(
            Client("A", "Active", joined: Now.AddDays(-2), status: "Active"),
            Client("B", "Gone", joined: Now.AddDays(-900), status: "Inactive"),
            Client("C", "Barred", joined: Now.AddDays(-12), status: "Blocked"));

        var items = await source.GetAsync(TenantId, Now.AddDays(-7), Now, CancellationToken.None);

        Assert.Equal(3, items.Count);
    }

    // DEC-277 D27-S3: Нові — the first visit within 30 days; Ходять — a visit within 30 days and not new; Зникли — the last
    // visit older; a person who never came is in none of them.
    [Fact]
    public async Task GetAsync_PutsEachClientInTheSegmentOfTheirAttendance()
    {
        var fresh = Client("N", "New", joined: Now.AddDays(-20));
        var walking = Client("W", "Walking", joined: Now.AddDays(-300));
        var gone = Client("G", "Gone", joined: Now.AddDays(-300));
        var never = Client("X", "Never", joined: Now.AddDays(-5));
        var summaries = new Dictionary<Guid, ClientVisitSummary>
        {
            [fresh.Id] = new(Now.AddDays(-10), Now.AddDays(-3), 2),
            [walking.Id] = new(Now.AddDays(-200), Now.AddDays(-4), 30),
            [gone.Id] = new(Now.AddDays(-200), Now.AddDays(-45), 12),
        };

        var items = (await Source(Visits(summaries), fresh, walking, gone, never)
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None)).Cast<ClientFeedItem>().ToDictionary(i => i.Client.Id);

        Assert.Equal(ClientSegment.New, items[fresh.Id].Segment);
        Assert.Equal(ClientSegment.Walking, items[walking.Id].Segment);
        Assert.Equal(ClientSegment.Gone, items[gone.Id].Segment);
        Assert.Null(items[never.Id].Segment);
    }

    // An erased client keeps its row — the relationship existed — but the row does not put the aggregate's
    // raw "[erased]" placeholder on screen as if it were a person's name.
    [Fact]
    public async Task GetAsync_AnErasedClient_KeepsItsRow_AndReadsAsErased()
    {
        var item = Assert.Single(await Source(Client("[erased]", "[erased]", joined: Now.AddDays(-5), erased: true))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("Deleted account", item.Title);
    }

    // A client with no name at all still has to be reachable — the row falls back to the email rather than
    // rendering a blank the operator cannot click with any confidence.
    [Fact]
    public async Task GetAsync_ANamelessClient_FallsBackToTheEmail_NotToABlankRow()
    {
        var item = Assert.Single(await Source(Client("", "", joined: Now.AddDays(-1), email: "walkin@studio.ua"))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("walkin@studio.ua", item.Title);
    }

    [Fact]
    public async Task GetAsync_NobodyJoinedInTheWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

    // #5698 — a face present/absent pair: the row's subject IS the client.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var client = Client("Daria", "Koval", joined: Now.AddDays(-3), linkedActorId: actorId);
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" }, client);

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnregisteredWalkInClient_HasNoFace()
    {
        var client = Client("Daria", "Koval", joined: Now.AddDays(-3), linkedActorId: null);

        var item = Assert.Single(await Source(client).GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    // #8286 — the visits ride on the row; the people do not depend on them.
    [Fact]
    public async Task GetAsync_CarriesTheVisitSummaryOfEachClientOntoItsRow()
    {
        var came = Client("Daria", "Koval", joined: Now.AddDays(-90));
        var never = Client("Olena", "Bondar", joined: Now.AddDays(-10));
        var summary = new ClientVisitSummary(Now.AddDays(-60), Now.AddDays(-2), 7);

        var items = await Source(Visits(new Dictionary<Guid, ClientVisitSummary> { [came.Id] = summary }), came, never)
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None);

        Assert.Equal(summary, items.Cast<ClientFeedItem>().Single(i => i.Client.Id == came.Id).Visits);
        Assert.Null(items.Cast<ClientFeedItem>().Single(i => i.Client.Id == never.Id).Visits);
    }

    // The cell's own safety net turns an exception into an EMPTY cell — «nobody joined», calm and wrong (#2168).
    [Fact]
    public async Task GetAsync_AFailedVisitsRead_KeepsThePeople_AndDropsOnlyTheirVisits()
    {
        var visits = Substitute.For<IClientVisitsClient>();
        visits.GetSummariesAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyDictionary<Guid, ClientVisitSummary>>>(_ => throw new InvalidOperationException("attendance is down"));

        var item = Assert.Single(await Source(visits, Client("Daria", "Koval", joined: Now.AddDays(-3)))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("Daria Koval", ((ClientFeedItem)item).DisplayName);
        Assert.Null(((ClientFeedItem)item).Visits);
    }

    // #8286 step 6a — the membership line and the state words ride on the row; a failed read drops them, not the people.
    [Fact]
    public async Task GetAsync_CarriesTheMembershipOfEachClientOntoItsRow()
    {
        var has = Client("Daria", "Koval", joined: Now.AddDays(-90));
        var none = Client("Olena", "Bondar", joined: Now.AddDays(-90));
        var summary = new ClientMembershipSummary("8 занять", DateOnly.FromDateTime(Now.AddDays(5).UtcDateTime), EndsSoon: true);

        var items = (await Source(Visits(new Dictionary<Guid, ClientVisitSummary>()), Memberships(new Dictionary<Guid, ClientMembershipSummary> { [has.Id] = summary }), null, has, none)
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None)).Cast<ClientFeedItem>().ToDictionary(i => i.Client.Id);

        Assert.Equal(summary, items[has.Id].Membership);
        Assert.Null(items[none.Id].Membership);
    }

    [Fact]
    public async Task GetAsync_ARelationshipWithinThirtyDaysIsNew_AnOlderOneIsNot()
    {
        var items = (await Source(Client("N", "New", joined: Now.AddDays(-29)), Client("O", "Old", joined: Now.AddDays(-31)))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None)).Cast<ClientFeedItem>().ToDictionary(i => i.DisplayName);

        Assert.True(items["N New"].IsNewRelationship);
        Assert.False(items["O Old"].IsNewRelationship);
    }

    [Fact]
    public async Task GetAsync_AFailedMembershipsRead_KeepsThePeople_AndDropsOnlyTheirMemberships()
    {
        var memberships = Substitute.For<IClientMembershipsClient>();
        memberships.GetSummariesAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyDictionary<Guid, ClientMembershipSummary>>>(_ => throw new InvalidOperationException("memberships are down"));

        var item = Assert.Single(await Source(Visits(new Dictionary<Guid, ClientVisitSummary>()), memberships, null, Client("Daria", "Koval", joined: Now.AddDays(-3)))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("Daria Koval", ((ClientFeedItem)item).DisplayName);
        Assert.Null(((ClientFeedItem)item).Membership);
    }

    private static IClientAwaitingPaymentClient Awaiting(IReadOnlyDictionary<Guid, ClientAwaitingPayment> owed)
    {
        var awaiting = Substitute.For<IClientAwaitingPaymentClient>();
        awaiting.GetAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>()).Returns(owed);
        return awaiting;
    }

    // #8286 step 6b — what a person owes rides on the row; a failed read drops the sum, never the people and never a guess.
    [Fact]
    public async Task GetAsync_CarriesWhatEachClientOwes_OntoItsRow()
    {
        var owes = Client("Daria", "Koval", joined: Now.AddDays(-90));
        var clear = Client("Olena", "Bondar", joined: Now.AddDays(-90));
        var sum = new ClientAwaitingPayment(2, 35_000);

        var items = (await Source(Visits(new Dictionary<Guid, ClientVisitSummary>()), null, Awaiting(new Dictionary<Guid, ClientAwaitingPayment> { [owes.Id] = sum }), null, owes, clear)
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None)).Cast<ClientFeedItem>().ToDictionary(i => i.Client.Id);

        Assert.Equal(sum, items[owes.Id].Awaiting);
        Assert.Null(items[clear.Id].Awaiting);
    }

    [Fact]
    public async Task GetAsync_AFailedPaymentsRead_KeepsThePeople_AndDropsOnlyTheSum()
    {
        var awaiting = Substitute.For<IClientAwaitingPaymentClient>();
        awaiting.GetAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyDictionary<Guid, ClientAwaitingPayment>>>(_ => throw new InvalidOperationException("payments are down"));

        var item = Assert.Single(await Source(Visits(new Dictionary<Guid, ClientVisitSummary>()), null, awaiting, null, Client("Daria", "Koval", joined: Now.AddDays(-3)))
            .GetAsync(TenantId, Now.AddDays(-365), Now, CancellationToken.None));

        Assert.Equal("Daria Koval", ((ClientFeedItem)item).DisplayName);
        Assert.Null(((ClientFeedItem)item).Awaiting);
    }

    private static IClientMembershipsClient Memberships(IReadOnlyDictionary<Guid, ClientMembershipSummary> summaries)
    {
        var memberships = Substitute.For<IClientMembershipsClient>();
        memberships.GetSummariesAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns(summaries);
        return memberships;
    }

    private static IClientVisitsClient Visits(IReadOnlyDictionary<Guid, ClientVisitSummary> summaries)
    {
        var visits = Substitute.For<IClientVisitsClient>();
        visits.GetSummariesAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ClientDto>>(), Arg.Any<CancellationToken>())
            .Returns(summaries);
        return visits;
    }

    private static ClientDto Client(
        string first, string last, DateTimeOffset joined,
        string status = "Active", bool erased = false, string email = "client@studio.ua", Guid? linkedActorId = null) =>
        new(Guid.NewGuid(), first, last, email, null, status, GdprConsentGiven: true, IsErased: erased,
            PrivateNote: null, LinkedActorId: linkedActorId, RelationshipStartedAt: joined);

    private static ClientsFeedSource Source(params ClientDto[] clients) => Source(faces: null, clients);

    private static ClientsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params ClientDto[] clients) =>
        Source(Visits(new Dictionary<Guid, ClientVisitSummary>()), faces, clients);

    private static ClientsFeedSource Source(IClientVisitsClient visits, params ClientDto[] clients) => Source(visits, faces: null, clients);

    private static ClientsFeedSource Source(IClientVisitsClient visits, IReadOnlyDictionary<Guid, string>? faces, params ClientDto[] clients) =>
        Source(visits, null, faces, clients);

    private static ClientsFeedSource Source(IClientVisitsClient visits, IClientMembershipsClient? memberships, IReadOnlyDictionary<Guid, string>? faces, params ClientDto[] clients) =>
        Source(visits, memberships, null, faces, clients);

    private static ClientsFeedSource Source(IClientVisitsClient visits, IClientMembershipsClient? memberships, IClientAwaitingPaymentClient? awaiting, IReadOnlyDictionary<Guid, string>? faces, params ClientDto[] clients) =>
        new(new FakeCrmAdminClient(clients), Localizer(), new FakePersonAvatarClient(faces), visits, memberships ?? Memberships(new Dictionary<Guid, ClientMembershipSummary>()), awaiting ?? Awaiting(new Dictionary<Guid, ClientAwaitingPayment>()), TimeProvider.System, NullLogger<ClientsFeedSource>.Instance);

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        private readonly IReadOnlyList<ClientDto> _clients;
        public FakeCrmAdminClient(IReadOnlyList<ClientDto> clients) => _clients = clients;

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ClientDto>>(
                [.. _clients.Where(c => c.RelationshipStartedAt >= from && c.RelationshipStartedAt <= to)]);

        // The retired screen's entry point. The cell does not use it: a roster you must search before it
        // shows you anything is the defect this fold removes.
        public Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken ct) => throw new NotSupportedException();

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }
}
