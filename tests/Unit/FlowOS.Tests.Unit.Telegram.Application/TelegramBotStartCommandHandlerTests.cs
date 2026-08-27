using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Handlers;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramBotStartCommandHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const long UserId = 111L;
    private const long ChatId = 222L;

    private static TelegramUpdate StartUpdate() =>
        new(1, "message", "/start", UserId, ChatId, null, null);

    private static TelegramUpdate DeepLinkUpdate(string payload) =>
        new(1, "message", $"/start {payload}", UserId, ChatId, null, null);

    private static TelegramUpdate NonStartUpdate() =>
        new(1, "message", "/help", UserId, ChatId, null, null);

    private static TelegramUpdate GroupStartUpdate(string? payload = null) =>
        new(1, "message", payload is null ? "/start" : $"/start {payload}", UserId, ChatId, null, null,
            ChatType: "Group");

    [Fact]
    public void CanHandle_StartMessage_ReturnsTrue()
    {
        var handler = BuildHandler(new FakeTelegramBindingRepository());
        Assert.True(handler.CanHandle(StartUpdate()));
    }

    [Fact]
    public void CanHandle_NonStartMessage_ReturnsFalse()
    {
        var handler = BuildHandler(new FakeTelegramBindingRepository());
        Assert.False(handler.CanHandle(NonStartUpdate()));
    }

    [Fact]
    public async Task HandleAsync_NewUser_CreatesPendingBindingAndSendsOnboardingPrompt()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        var binding = await new GetTelegramIdentityBindingHandler(repo)
            .HandleAsync(new GetTelegramIdentityBindingQuery(Tenant, UserId), CancellationToken.None);

        Assert.NotNull(binding);
        Assert.Equal(TelegramBindingStatus.Pending, binding.Status);
        // #4514 — the onboarding prompt now always carries an adoption-code parameter; see
        // HandleAsync_NewUser_OnboardingPromptCarriesAnAdoptionCode below for that assertion.
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartOnboardingPrompt, Arg.Any<string>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<string, string>>());
    }

    // #4514 — the onboarding prompt is the reply that greets a still-Pending binding, so it is the one
    // that must carry the adoption code: without it, Notifications settings has nothing for a person to
    // type in.
    [Fact]
    public async Task HandleAsync_NewUser_OnboardingPromptCarriesAnAdoptionCode()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var adoptionCodes = new FakeAdoptionCodeRepository();
        var handler = BuildHandler(repo, sender, adoptionCodes: adoptionCodes);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartOnboardingPrompt, Arg.Any<string>(), Arg.Any<CancellationToken>(),
            Arg.Is<IReadOnlyDictionary<string, string>>(p => p.ContainsKey("Code") && !string.IsNullOrEmpty(p["Code"])));

        var stored = await adoptionCodes.FindRedeemableForTelegramUserAsync(
            Tenant, UserId, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.NotNull(stored);
    }

    // Telegram redelivers webhooks; a still-Pending account may also send /start twice on its own. Either
    // way the second onboarding prompt must carry the SAME code the first one did, or a person reading an
    // earlier reply would type a code Confirm no longer recognises.
    [Fact]
    public async Task HandleAsync_SecondBareStartForAStillPendingBinding_ReusesTheSameAdoptionCode()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var adoptionCodes = new FakeAdoptionCodeRepository();
        var handler = BuildHandler(repo, sender, adoptionCodes: adoptionCodes);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);
        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        var calls = sender.ReceivedCalls().ToList();
        Assert.Equal(2, calls.Count);
        var firstParams = (IReadOnlyDictionary<string, string>?)calls[0].GetArguments()[5];
        var secondParams = (IReadOnlyDictionary<string, string>?)calls[1].GetArguments()[5];
        Assert.Equal(firstParams!["Code"], secondParams!["Code"]);
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_SendsWelcomeBack()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, new PlatformActorId(Guid.NewGuid()), null, null), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartWelcomeBack, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RevokedBinding_SendsRevoked()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, null, null, null), CancellationToken.None);
        var revoke = new RevokeTelegramBindingHandler(repo);
        await revoke.HandleAsync(new RevokeTelegramBindingCommand(Tenant, UserId, "test"), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartRevoked, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static TelegramBotStartCommandHandler BuildHandler(
        FakeTelegramBindingRepository repo,
        INotificationSender? sender = null,
        ITelegramLinkCodeRepository? codes = null,
        ITelegramBindingAdoptionCodeRepository? adoptionCodes = null)
    {
        return new TelegramBotStartCommandHandler(
            new BindTelegramIdentityHandler(repo),
            new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            new ConsumeTelegramLinkCodeHandler(codes ?? new FakeLinkCodeRepository(), TimeProvider.System),
            new IssueTelegramBindingAdoptionCodeHandler(
                adoptionCodes ?? new FakeAdoptionCodeRepository(), TimeProvider.System),
            sender ?? Substitute.For<INotificationSender>());
    }

    // #4514 — the bare-/start adoption code, in memory.
    private sealed class FakeAdoptionCodeRepository : ITelegramBindingAdoptionCodeRepository
    {
        private readonly List<TelegramBindingAdoptionCode> _store = [];

        public Task<TelegramBindingAdoptionCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramBindingAdoptionCode?> FindRedeemableForTelegramUserAsync(
            TenantId tenantId, long telegramUserId, DateTimeOffset now, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.TelegramUserId == telegramUserId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramBindingAdoptionCode code, CancellationToken ct)
        {
            _store.Add(code);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken ct) => Task.FromResult(true);
    }

    // #2570 — the deep link's one-time code, in memory.
    private sealed class FakeLinkCodeRepository : ITelegramLinkCodeRepository
    {
        private readonly List<TelegramLinkCode> _store = [];

        public void Seed(TelegramLinkCode code) => _store.Add(code);

        public Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken ct)
            => Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.ActorId == actorId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramLinkCode linkCode, CancellationToken ct)
        {
            _store.Add(linkCode);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken ct) => Task.FromResult(true);
    }
    // #2570 — THE DEEP LINK IS THE ONLY THING THAT SAYS WHO IS CONNECTING.
    //
    // Before this, the sole caller that could create a binding passed ActorId: null, so `Activate` was
    // unreachable, every binding stayed Pending with no client, and `FindActiveByActorIdAsync` returned
    // null for everyone — meaning EVERY Telegram notification the product raised died as
    // RecipientNotResolved. These tests pin the payload path that finally produces a real recipient.
    [Fact]
    public async Task CanHandle_StartWithPayload_ReturnsTrue()
    {
        var handler = BuildHandler(new FakeTelegramBindingRepository());

        // The exact-string match that used to be here meant a Telegram deep link — delivered as
        // "/start <payload>" — was not handled at all.
        Assert.True(handler.CanHandle(DeepLinkUpdate("code-abc")));
    }

    [Fact]
    public async Task StartWithAValidCode_BindsTheBotToThatPersonAndActivatesIt()
    {
        var repo = new FakeTelegramBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        codes.Seed(TelegramLinkCode.Issue(Tenant, actorId, "code-abc", DateTimeOffset.UtcNow));

        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender, codes);

        await handler.HandleAsync(Tenant, DeepLinkUpdate("code-abc"), CancellationToken.None);

        var binding = await repo.FindAsync(Tenant, UserId, CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(TelegramBindingStatus.Active, binding!.Status);
        Assert.Equal(actorId, binding.ActorId);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartLinked, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // Telegram redelivers webhooks, and a person can tap their link twice. The code is single-use, so the
    // second arrival must bind nobody new — and must not blow up inside the webhook either.
    [Fact]
    public async Task ReplayingTheSameLink_BindsNobodyNew()
    {
        var repo = new FakeTelegramBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        codes.Seed(TelegramLinkCode.Issue(Tenant, actorId, "code-abc", DateTimeOffset.UtcNow));

        var handler = BuildHandler(repo, codes: codes);

        await handler.HandleAsync(Tenant, DeepLinkUpdate("code-abc"), CancellationToken.None);
        await handler.HandleAsync(Tenant, DeepLinkUpdate("code-abc"), CancellationToken.None);

        var binding = await repo.FindAsync(Tenant, UserId, CancellationToken.None);
        Assert.Equal(TelegramBindingStatus.Active, binding!.Status);
        Assert.Equal(actorId, binding.ActorId);
    }

    // A stranger typing "/start whatever" into the bot is an ordinary event, not an exception — but a bad
    // code must NEVER produce a recipient. They are greeted, and bound to nobody.
    [Fact]
    public async Task StartWithAnUnknownCode_BindsNobody()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = BuildHandler(repo, codes: new FakeLinkCodeRepository());

        await handler.HandleAsync(Tenant, DeepLinkUpdate("not-a-real-code"), CancellationToken.None);

        var binding = await repo.FindAsync(Tenant, UserId, CancellationToken.None);
        Assert.NotNull(binding);
        Assert.Equal(TelegramBindingStatus.Pending, binding!.Status);
        Assert.Null(binding.ActorId);
    }

    // #4503 — a /start typed in a GROUP must bind nothing: the group would otherwise become that
    // person's notification chat, and their bookings and payments would be delivered in front of
    // whoever else is in it. The bot's can_join_groups default makes this reachable without any
    // FlowOS setting.
    [Fact]
    public async Task HandleAsync_StartInAGroup_BindsNothing_AndSendsWrongChatType()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, GroupStartUpdate(), CancellationToken.None);

        var binding = await repo.FindAsync(Tenant, UserId, CancellationToken.None);
        Assert.Null(binding);
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartWrongChatType, null, Arg.Any<CancellationToken>());
    }

    // A deep-link payload does not earn an exception either — the group refusal comes first, before the
    // link code is even looked at, so a valid code typed into a group still binds nobody.
    [Fact]
    public async Task HandleAsync_DeepLinkInAGroup_BindsNothing_AndDoesNotConsumeTheCode()
    {
        var repo = new FakeTelegramBindingRepository();
        var codes = new FakeLinkCodeRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        codes.Seed(TelegramLinkCode.Issue(Tenant, actorId, "code-abc", DateTimeOffset.UtcNow));
        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender, codes);

        await handler.HandleAsync(Tenant, GroupStartUpdate("code-abc"), CancellationToken.None);

        var binding = await repo.FindAsync(Tenant, UserId, CancellationToken.None);
        Assert.Null(binding);

        // The code must still be redeemable afterward — the group attempt did not burn it.
        var code = await codes.FindRedeemableForActorAsync(Tenant, actorId, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.NotNull(code);
    }
}
