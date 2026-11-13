using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// #3858's test plan (issue #3858): "unrecognized PSID creates Pending; PSID + valid ref code activates
// with the correlated actor; invalid/expired/already-used code binds nobody (same non-throwing contract
// as ConsumeTelegramLinkCodeHandler)." Exercises the real ConsumeMessengerLinkCodeHandler and
// BindMessengerIdentityHandler against fakes — same shape as TelegramBotStartCommandHandlerTests.
public sealed class MessengerWebhookProcessorTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MetaPageId PageId = new("page-1");
    private const string PageIdRaw = "page-1";

    private static MessengerWebhookProcessor BuildProcessor(
        FakePageConnectionRepository pages, FakeBindingRepository bindings, FakeLinkCodeRepository codes) =>
        new(
            pages,
            bindings,
            new ConsumeMessengerLinkCodeHandler(codes, TimeProvider.System),
            new BindMessengerIdentityHandler(bindings),
            new PlatformMessengerInboundHandler(new FakePlatformBindingRepository(), TimeProvider.System),
            new PlatformMessengerOptions(),
            NullLogger<MessengerWebhookProcessor>.Instance);

    private static FakePageConnectionRepository ConnectedFacebookPage() =>
        new(MessengerPageConnection.Connect(Tenant, PageId, MessengerSurface.Facebook, "token", DateTimeOffset.UtcNow));

    private static string WebhookJson(string senderId, string? refCode = null, bool asMessage = true)
    {
        var referral = refCode is null ? "" : $",\"referral\":{{\"ref\":\"{refCode}\"}}";
        var message = asMessage ? ",\"message\":{\"mid\":\"m1\"}" : "";

        return "{\"object\":\"page\",\"entry\":[{\"id\":\"" + PageIdRaw + "\",\"messaging\":[{\"sender\":{\"id\":\""
            + senderId + "\"}" + referral + message + "}]}]}";
    }

    [Fact]
    public async Task UnrecognizedPsid_NoRefCode_CreatesPendingBinding()
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var processor = BuildProcessor(pages, bindings, codes);

        await processor.ProcessAsync(WebhookJson("psid-1"), CancellationToken.None);

        var binding = await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-1", CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(MessengerBindingStatus.Pending, binding!.Status);
        Assert.Null(binding.ActorId);
    }

    [Fact]
    public async Task PsidWithValidRefCode_ActivatesWithTheCorrelatedActor()
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var linkCode = MessengerLinkCode.Issue(Tenant, actorId, MessengerSurface.Facebook, "good-code", DateTimeOffset.UtcNow);
        var codes = new FakeLinkCodeRepository(linkCode);
        var processor = BuildProcessor(pages, bindings, codes);

        await processor.ProcessAsync(WebhookJson("psid-2", "good-code"), CancellationToken.None);

        var binding = await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-2", CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(MessengerBindingStatus.Active, binding!.Status);
        Assert.Equal(actorId, binding.ActorId);
    }

    [Theory]
    [InlineData("unknown-code")]
    [InlineData("")]
    public async Task InvalidOrMissingRefCode_BindsNobody_StaysPending(string refCode)
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var processor = BuildProcessor(pages, bindings, codes);

        var json = string.IsNullOrEmpty(refCode) ? WebhookJson("psid-3") : WebhookJson("psid-3", refCode);
        await processor.ProcessAsync(json, CancellationToken.None);

        var binding = await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-3", CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(MessengerBindingStatus.Pending, binding!.Status);
        Assert.Null(binding.ActorId);
    }

    [Fact]
    public async Task AlreadyUsedCode_BindsNobody()
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var linkCode = MessengerLinkCode.Issue(Tenant, new PlatformActorId(Guid.NewGuid()), MessengerSurface.Facebook, "used-code", DateTimeOffset.UtcNow);
        linkCode.Consume(DateTimeOffset.UtcNow);
        var codes = new FakeLinkCodeRepository(linkCode);
        var processor = BuildProcessor(pages, bindings, codes);

        await processor.ProcessAsync(WebhookJson("psid-4", "used-code"), CancellationToken.None);

        var binding = await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-4", CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(MessengerBindingStatus.Pending, binding!.Status);
    }

    [Fact]
    public async Task NoLiveConnectionForPage_EntrySkipped_NoBindingCreated()
    {
        var pages = new FakePageConnectionRepository(null);
        var bindings = new FakeBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var processor = BuildProcessor(pages, bindings, codes);

        await processor.ProcessAsync(WebhookJson("psid-5"), CancellationToken.None);

        Assert.Empty(bindings.All);
    }

    [Fact]
    public async Task ActualMessage_UpdatesLastMessageSeen()
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var processor = BuildProcessor(pages, bindings, codes);

        await processor.ProcessAsync(WebhookJson("psid-6"), CancellationToken.None);

        var binding = await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-6", CancellationToken.None);
        Assert.NotNull(binding!.LastMessageAtUtc);
    }

    internal sealed class FakePageConnectionRepository(MessengerPageConnection? connection) : IMessengerPageConnectionRepository
    {
        public Task<MessengerPageConnection?> FindAsync(TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connection);

        public Task<MessengerPageConnection?> FindConnectedByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connection);

        public Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MessengerPageConnection>>(connection is null ? [] : [connection]);

        public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connection);

        public Task AddAsync(MessengerPageConnection c, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    internal sealed class FakeBindingRepository : IMessengerIdentityBindingRepository
    {
        public List<MessengerIdentityBinding> All { get; } = [];

        public Task<MessengerIdentityBinding?> FindAsync(
            TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken ct) =>
            Task.FromResult(All.FirstOrDefault(b =>
                b.TenantId == tenantId && b.PageId == pageId && b.Surface == surface && b.PageScopedUserId == pageScopedUserId));

        public Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(
            TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(All.FirstOrDefault(b =>
                b.TenantId == tenantId && b.ActorId == actorId && b.PageId == pageId && b.Surface == surface
                && b.Status == MessengerBindingStatus.Active));

        public Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(
            TenantId tenantId, PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MessengerIdentityBinding>>(
                All.Where(b => b.TenantId == tenantId && b.ActorId == actorId).ToList());

        public Task AddAsync(MessengerIdentityBinding binding, CancellationToken ct)
        {
            All.Add(binding);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    internal sealed class FakeLinkCodeRepository(MessengerLinkCode? seeded = null) : IMessengerLinkCodeRepository
    {
        public Task<MessengerLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken ct) =>
            Task.FromResult(seeded is not null && seeded.TenantId == tenantId && seeded.Code == code ? seeded : null);

        public Task<MessengerLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, DateTimeOffset now, CancellationToken ct) =>
            Task.FromResult<MessengerLinkCode?>(null);

        public Task AddAsync(MessengerLinkCode linkCode, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> SaveChangesAsync(CancellationToken ct) => Task.FromResult(true);
    }

    // ── #7121: the platform account is routed BEFORE the cross-tenant studio lookup ────────────────

    private static string InstagramWebhookJson(string accountId, string senderId, string refCode) =>
        "{\"object\":\"instagram\",\"entry\":[{\"id\":\"" + accountId + "\",\"messaging\":[{\"sender\":{\"id\":\""
        + senderId + "\"},\"referral\":{\"ref\":\"" + refCode + "\"},\"message\":{\"mid\":\"m1\"}}]}]}";

    [Fact]
    public async Task APlatformAccountEntry_ActivatesThePersonBinding_AndNeverTouchesTheStudioPath()
    {
        var platformBindings = new FakePlatformBindingRepository();
        var options = new PlatformMessengerOptions
        {
            FacebookPageId = "fb-platform",
            InstagramAccountId = "ig-platform",
            InstagramUsername = "flowos.in.ua",
            PageAccessToken = "secret",
        };
        var actor = PlatformActorId.New();
        var link = await new IssuePlatformMessengerBindingHandler(platformBindings, options, TimeProvider.System)
            .HandleAsync(new IssuePlatformMessengerBindingCommand(actor, MessengerSurface.Instagram), default);

        // A studio Page that happens to share the id would be a tenant lookup; there is none registered at all.
        var studioPages = new FakePageConnectionRepository(null);
        var studioBindings = new FakeBindingRepository();
        var processor = new MessengerWebhookProcessor(
            studioPages, studioBindings,
            new ConsumeMessengerLinkCodeHandler(new FakeLinkCodeRepository(), TimeProvider.System),
            new BindMessengerIdentityHandler(studioBindings),
            new PlatformMessengerInboundHandler(platformBindings, TimeProvider.System),
            options,
            NullLogger<MessengerWebhookProcessor>.Instance);

        await processor.ProcessAsync(InstagramWebhookJson("ig-platform", "igsid-1", link.Code), CancellationToken.None);

        var binding = Assert.Single(platformBindings.Rows);
        Assert.True(binding.IsActive);
        Assert.Equal(actor, binding.ActorId);
        Assert.Equal("igsid-1", binding.PageScopedUserId);
        Assert.Null(await studioBindings.FindAsync(Tenant, new MetaPageId("ig-platform"), MessengerSurface.Instagram, "igsid-1", default));
    }

    [Fact]
    public async Task AStudioPageEntry_StillTakesTheStudioPath_WhenAPlatformAccountIsConfigured()
    {
        var pages = ConnectedFacebookPage();
        var bindings = new FakeBindingRepository();
        var platformBindings = new FakePlatformBindingRepository();
        var processor = new MessengerWebhookProcessor(
            pages, bindings,
            new ConsumeMessengerLinkCodeHandler(new FakeLinkCodeRepository(), TimeProvider.System),
            new BindMessengerIdentityHandler(bindings),
            new PlatformMessengerInboundHandler(platformBindings, TimeProvider.System),
            new PlatformMessengerOptions
            {
                FacebookPageId = "fb-platform",
                PageAccessToken = "secret",
            },
            NullLogger<MessengerWebhookProcessor>.Instance);

        await processor.ProcessAsync(WebhookJson("psid-1"), CancellationToken.None);

        Assert.NotNull(await bindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-1", default));
        Assert.Empty(platformBindings.Rows);
    }

    private static MessengerWebhookProcessor PlatformProcessor(
        FakePlatformBindingRepository platformBindings, PlatformMessengerOptions options, FakeBindingRepository studioBindings) =>
        new(
            new FakePageConnectionRepository(null), studioBindings,
            new ConsumeMessengerLinkCodeHandler(new FakeLinkCodeRepository(), TimeProvider.System),
            new BindMessengerIdentityHandler(studioBindings),
            new PlatformMessengerInboundHandler(platformBindings, TimeProvider.System),
            options,
            NullLogger<MessengerWebhookProcessor>.Instance);

    // A platform entry with an incomplete configuration must be dropped LOUDLY, not routed to the studio
    // path where it would vanish as "no live page connection".
    [Fact]
    public async Task APlatformEntry_WithAnIncompleteConfiguration_IsNotRoutedToTheStudioPath()
    {
        var platformBindings = new FakePlatformBindingRepository();
        var studioBindings = new FakeBindingRepository();
        var options = new PlatformMessengerOptions { FacebookPageId = "page-1" };   // no token
        var processor = PlatformProcessor(platformBindings, options, studioBindings);

        await processor.ProcessAsync(WebhookJson("psid-1"), CancellationToken.None);

        Assert.Empty(platformBindings.Rows);
        Assert.Null(await studioBindings.FindAsync(Tenant, PageId, MessengerSurface.Facebook, "psid-1", default));
    }

    // One bad event must not fail the payload: Meta would redeliver all of it, and every other person's
    // event would be blocked behind this one.
    [Fact]
    public async Task OneFailingPlatformEvent_DoesNotStopTheOthers_AndItsChangesAreDiscarded()
    {
        var platformBindings = new FakePlatformBindingRepository();
        var options = new PlatformMessengerOptions { FacebookPageId = "fb-platform", PageAccessToken = "secret" };
        var issue = new IssuePlatformMessengerBindingHandler(platformBindings, options, TimeProvider.System);
        var first = await issue.HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);
        var second = await issue.HandleAsync(new IssuePlatformMessengerBindingCommand(PlatformActorId.New(), MessengerSurface.Facebook), default);
        var processor = PlatformProcessor(platformBindings, options, new FakeBindingRepository());

        string Event(string psid, string code) =>
            "{\"sender\":{\"id\":\"" + psid + "\"},\"referral\":{\"ref\":\"" + code + "\"},\"message\":{\"mid\":\"m\"}}";
        var payload = "{\"object\":\"page\",\"entry\":[{\"id\":\"fb-platform\",\"messaging\":["
            + Event("psid-1", first.Code) + "," + Event("psid-2", second.Code) + "]}]}";

        platformBindings.FailNextSave = true;
        await processor.ProcessAsync(payload, CancellationToken.None);

        Assert.Equal(1, platformBindings.DiscardCount);
        Assert.Equal(PlatformMessengerBindingStatus.Active, platformBindings.Rows.Single(b => b.Code == second.Code).Status);
    }
}
