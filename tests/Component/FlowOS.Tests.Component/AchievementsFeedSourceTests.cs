using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Gamification;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2506 — «Досягнення», the folded /admin/gamification screen. The source's job is the projection the
// retired screen could not do: unlocks across ALL clients on a time axis, each carrying the name of the
// client who earned it (a name the Gamification module does not own — CRM does, so the Web layer
// composes the two reads).
public sealed class AchievementsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset To = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset From = To.AddDays(-90);

    [Fact]
    public async Task GetAsync_ProjectsClientNameAsTheRowsSubject()
    {
        var unlockedAt = To.AddDays(-3);
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", "Daria Koval", unlockedAt));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        var item = Assert.Single(items);
        // The card's top line answers "who is progressing?" — the question the cell exists for.
        Assert.Equal("Daria Koval", item.StudioName);
        Assert.Equal(unlockedAt, item.FeedTime);
        Assert.Equal(FeedItemKind.Achievement, item.Kind);
    }

    [Fact]
    public async Task GetAsync_LocalizesTheType_NeverLeaksTheRawEnumName()
    {
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", "Daria Koval", To.AddDays(-1)));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        // The retired grid rendered AchievementType.ToString() straight into a column — the same leak
        // #2440 fixed for payment status. "FirstBooking" must not reach a user.
        Assert.Equal("First booking", Assert.Single(items).Title);
    }

    [Fact]
    public async Task GetAsync_AnUnmappedType_FallsBackToItsName_RatherThanRenderingBlank()
    {
        // A new AchievementType shipping before its resource string should look untranslated, not
        // invisible: a blank row is a row nobody can act on or report.
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "SomeFutureType", "Oleh P.", To.AddDays(-1)));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal("SomeFutureType", Assert.Single(items).Title);
    }

    [Fact]
    public async Task GetAsync_AnUnresolvableClient_SaysSo_RatherThanRenderingAnEmptyLine()
    {
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstPayment", ClientDisplayName: null, To.AddDays(-1)));

        var items = await source.GetAsync(TenantId, From, To, CancellationToken.None);

        Assert.Equal("Unknown client", Assert.Single(items).StudioName);
    }

    [Fact]
    public async Task GetAsync_AnUnlockIsAnInstant_NotASpan()
    {
        var unlockedAt = To.AddDays(-10);
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "TenBookings", "Iryna L.", unlockedAt));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        // It happened at a point in time; it does not run from A to B like a class does.
        Assert.Equal(unlockedAt, item.StartUtc);
        Assert.Equal(unlockedAt, item.EndUtc);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
    {
        var source = Source();

        Assert.Empty(await source.GetAsync(TenantId, From, To, CancellationToken.None));
    }

    [Fact]
    public async Task A_NonPro_Studio_Has_No_Achievements_Cell_EvenWhenUnlocksExist()
    {
        // #3182 — Gamification is Pro-gated: a non-Pro studio's «Досягнення» cell is empty (absent from the
        // ring), even though an unlock row exists here. The read gate stands on its own; the accrual is
        // gated too, so in production a non-Pro tenant never has rows to begin with.
        var source = Source(isPro: false,
            new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", "Daria Koval", To.AddDays(-1)));

        Assert.Empty(await source.GetAsync(TenantId, From, To, CancellationToken.None));
    }

    // #5698 — a face present/absent pair: the row's subject is the client who earned it.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var source = Source(
            faces: new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" },
            new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", "Daria Koval", To.AddDays(-1), actorId));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnlinkedClient_HasNoFace()
    {
        var source = Source(new TenantAchievementView(Guid.NewGuid(), Guid.NewGuid(), "FirstBooking", "Daria Koval", To.AddDays(-1)));

        var item = Assert.Single(await source.GetAsync(TenantId, From, To, CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    private static AchievementsFeedSource Source(params TenantAchievementView[] views) =>
        BuildSource(true, null, views);

    private static AchievementsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params TenantAchievementView[] views) =>
        BuildSource(true, faces, views);

    // #3586 — the Pro gate is resolved per load from a child scope (ADR-0014), not constructor-injected,
    // so the double now has to be reached through a container rather than handed straight in.
    private static AchievementsFeedSource Source(bool isPro, params TenantAchievementView[] views) =>
        BuildSource(isPro, null, views);

    private static AchievementsFeedSource BuildSource(bool isPro, IReadOnlyDictionary<Guid, string>? faces, TenantAchievementView[] views)
    {
        var services = new ServiceCollection();
        services.AddScoped<IProEntitlementQuery>(_ => new FakeProEntitlement(isPro));
        var provider = services.BuildServiceProvider();
        return new AchievementsFeedSource(
            new FakeGamificationAdminClient(views),
            Localizer(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FakePersonAvatarClient(faces));
    }

    // The REAL resource set (same ResourcesPath the app configures — the "Localization" segment comes from
    // PublicResource's own namespace), so a missing or renamed key fails this test rather than passing
    // against a stub dictionary that agrees with whatever the code asks for.
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeGamificationAdminClient : IGamificationAdminClient
    {
        private readonly IReadOnlyList<TenantAchievementView> _views;
        public FakeGamificationAdminClient(IReadOnlyList<TenantAchievementView> views) => _views = views;

        public Task<IReadOnlyList<TenantAchievementView>> GetInWindowAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult(_views);
    }

    private sealed class FakeProEntitlement : IProEntitlementQuery
    {
        private readonly bool _isPro;
        public FakeProEntitlement(bool isPro) => _isPro = isPro;
        public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(_isPro);
        public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(_isPro);
        public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
