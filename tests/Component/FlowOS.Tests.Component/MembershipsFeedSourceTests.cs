using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2529 — «Абонементи», the folded /admin/memberships screen (which showed nothing until you picked a
// client). The domain hands the cell its axis: a membership has a ValidUntil, so the row's time is when it
// RUNS OUT — and the cell answers "what is running out, and when".
public sealed class MembershipsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task GetAsync_TheRowSitsAtTheExpiry_NotTheStart()
    {
        var expiry = Now.AddDays(20);
        var source = Source(View("Daria Koval", "10 visits", "Active", visits: 4, validUntil: expiry));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal(expiry, item.FeedTime);   // the axis IS the running-out
        Assert.Equal("10 visits", item.Title);
        Assert.Contains("Daria Koval", item.StudioName);
    }

    // The one a status cannot tell you: an Active, in-date membership with NO VISITS LEFT cannot be used.
    // Nothing in its status says so, and an operator reading only the status would be misled.
    [Fact]
    public async Task GetAsync_ASpentMembership_SaysSo_EvenThoughItIsStillActiveAndInDate()
    {
        var source = Source(View("Daria Koval", "10 visits", "Active", visits: 0, validUntil: Now.AddDays(30)));

        var items = await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None);
        var item = Assert.Single(items);

        Assert.Contains("No visits left", item.StudioName);
        Assert.True(items.OfType<MembershipFeedItem>().Single().IsSpent);
    }

    [Fact]
    public async Task GetAsync_AnActiveMembershipWithVisits_ShowsWhatIsLeft()
    {
        var source = Source(View("Oleh P.", "10 visits", "Active", visits: 3, validUntil: Now.AddDays(30)));

        Assert.Contains("3 visits left",
            Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).StudioName);
    }

    // Status is not filtered — it places the row, it does not select which rows exist.
    [Fact]
    public async Task GetAsync_CarriesEveryStatus_AndLocalizesIt()
    {
        var source = Source(
            View("A", "Plan", "Active", 5, Now.AddDays(10)),
            View("B", "Plan", "Suspended", 5, Now.AddDays(10)),
            View("C", "Plan", "Expired", 0, Now.AddDays(-10)));

        var items = await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None);

        Assert.Equal(3, items.Count);
        // …and never the raw enum name, which is what the retired row rendered.
        Assert.Contains(items, i => i.StudioName.Contains("Suspended"));
        Assert.Contains(items, i => i.StudioName.Contains("Expired"));
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

    // #5698 — a face present/absent pair: the row's subject is the client whose membership it is.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var view = View("Daria Koval", "10-class pack", "Active", 5, Now.AddDays(30), clientActorId: actorId);
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" }, view);

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnlinkedClient_HasNoFace()
    {
        var view = View("Daria Koval", "10-class pack", "Active", 5, Now.AddDays(30), clientActorId: null);

        var item = Assert.Single(await Source(view).GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    // #6736 — an unlimited membership stores 0 visits by construction; its row says «Безліміт», never «spent».
    // #8655 — expiry is derived from ValidUntil and never stored: a lapsed membership is Active in the store.
    [Theory]
    [InlineData("Active")]
    [InlineData("Suspended")]
    public async Task GetAsync_AMembershipPastItsTerm_SaysSo_WhateverItsStoredStatus(string status)
    {
        var lapsed = View("Daria Koval", "10 visits", status, visits: 4, validUntil: Now.AddDays(-5)) with { HasLapsed = true };

        var item = Assert.Single(await Source(lapsed).GetAsync(TenantId, Now.AddDays(-30), Now, CancellationToken.None));

        Assert.Contains(Localizer()["MembershipStatus.Expired"].Value, item.StudioName);
        Assert.False(((FlowOS.Web.Memberships.MembershipFeedItem)item).IsActive);
    }

    [Fact]
    public async Task GetAsync_AnUnlimitedMembership_ReadsUnlimited_NotSpent()
    {
        var unlimited = View("Daria Koval", "Monthly", "Active", visits: 0, validUntil: Now.AddDays(20)) with { IsUnlimited = true };

        var item = Assert.Single(await Source(unlimited).GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Contains(Localizer()["Membership.Unlimited"].Value, item.StudioName);
        Assert.DoesNotContain(Localizer()["Membership.Spent"].Value, item.StudioName);
        Assert.False(((FlowOS.Web.Memberships.MembershipFeedItem)item).IsSpent);
    }

    // #6726 — a client whose name is blank (not just null) reads «Невідомий клієнт», never an empty slot before the status.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAsync_ABlankClientName_FallsBackToTheUnknownClientLabel(string name)
    {
        var item = Assert.Single(await Source(View(name, "8 visits", "Active", 3, DateTimeOffset.UtcNow.AddDays(10)))
            .GetAsync(TenantId, DateTimeOffset.UtcNow.AddDays(-90), DateTimeOffset.UtcNow.AddDays(90), CancellationToken.None));

        Assert.StartsWith(Localizer()["Achievement.UnknownClient"].Value, item.StudioName);
    }

    private static TenantMembershipView View(string client, string plan, string status, int visits, DateTimeOffset validUntil, Guid? clientActorId = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), client, plan, status, visits, validUntil.AddDays(-30), validUntil, clientActorId);

    private static MembershipsFeedSource Source(params TenantMembershipView[] views) => Source(faces: null, views);

    private static MembershipsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params TenantMembershipView[] views) =>
        new(new FakeMembershipAdminClient(views), Localizer(), new FakePersonAvatarClient(faces));

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeMembershipAdminClient : IMembershipAdminClient
    {
        public Task<SpaceMembershipMembers?> GetMembersAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken) => Task.FromResult<SpaceMembershipMembers?>(null);
        public Task AddMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<TenantGiftView>> GetUnactivatedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantGiftView>>([]);
        public Task<IReadOnlyList<TenantReturnedGiftView>> GetReturnedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantReturnedGiftView>>([]);

        private readonly IReadOnlyList<TenantMembershipView> _views;
        public FakeMembershipAdminClient(IReadOnlyList<TenantMembershipView> views) => _views = views;

        public Task<IReadOnlyList<TenantMembershipView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_views);

        public Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken ct, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null, int seats = 1, bool allowsChildren = false) => throw new NotSupportedException();
        public Task<MembershipDto> UpdateMembershipAsync(TenantId tenantId, Guid membershipId, string planName, int visits, bool isUnlimited, DateTimeOffset validFrom, DateTimeOffset validUntil, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> ResumeMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> ExtendMembershipAsync(TenantId tenantId, Guid membershipId, DateTimeOffset newValidUntil, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MembershipDto>> GetExpiringAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipDto> SuspendMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsByPlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());

        public Task<IReadOnlyList<MembershipPlanDto>> GetPlansAsync(TenantId tenantId, bool activeOnly, CancellationToken ct) => throw new NotSupportedException();
        public Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken ct, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null, int seats = 1, bool allowsChildren = false) => throw new NotSupportedException();
        public Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken ct, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null, PlanSharingEdit? sharing = null) => throw new NotSupportedException();
        public Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken ct) => throw new NotSupportedException();
    }
}
