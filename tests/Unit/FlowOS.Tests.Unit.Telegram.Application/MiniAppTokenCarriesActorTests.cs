using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #3016 — the Mini App token had no PlatformActorId, so even a fully linked person's session could not
// address their own data: the handler COMPUTED isLinked and then threw the actor away. Every read in the
// app keys off the actor, so «Актуальне» in the Mini App was unbuildable on that token.
//
// These assert the identity decision itself, because that is where the security lives: the actor rides
// the token when — and only when — the binding is genuinely active. An unlinked session still receives a
// token (it needs one to learn that it is unlinked), and the ABSENCE of the actor is what stops that
// token from being a key to anything.
public sealed class MiniAppTokenCarriesActorTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private const long TelegramUserId = 777001;

    [Fact]
    public async Task ActiveBinding_PutsTheBoundActorInTheToken()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var binding = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, null, "Оксана", "uk");
        binding.Activate(actor);

        var (handler, jwt) = Build(binding);

        var result = await handler.HandleAsync(new IssueTelegramMiniAppTokenCommand(Tenant, "valid"), CancellationToken.None);

        Assert.True(result.IsValid);
        Assert.True(result.IsLinked);
        Assert.Equal(actor, jwt.LastActorId);
    }

    [Fact]
    public async Task NoBinding_IssuesATokenWithNoActor()
    {
        var (handler, jwt) = Build(binding: null);

        var result = await handler.HandleAsync(new IssueTelegramMiniAppTokenCommand(Tenant, "valid"), CancellationToken.None);

        // Still a valid session — the Mini App needs a token to render the «not linked» screen.
        Assert.True(result.IsValid);
        Assert.False(result.IsLinked);
        Assert.Null(jwt.LastActorId);
    }

    [Fact]
    public async Task PendingBinding_IssuesNoActor()
    {
        var binding = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, null, "Оксана", "uk");

        var (handler, jwt) = Build(binding);

        var result = await handler.HandleAsync(new IssueTelegramMiniAppTokenCommand(Tenant, "valid"), CancellationToken.None);

        Assert.False(result.IsLinked);
        Assert.Null(jwt.LastActorId);
    }

    // The trap worth a test of its own: a REVOKED binding still carries the ActorId it was activated
    // with. Keying the token on `ActorId is not null` instead of on the binding being Active would hand
    // a revoked account a working key — the person who disconnected Telegram would go on reading their
    // bookings through it. That is why the handler reuses the same condition that produces isLinked.
    [Fact]
    public async Task RevokedBinding_IssuesNoActor_EvenThoughItStillCarriesOne()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var binding = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, null, "Оксана", "uk");
        binding.Activate(actor);
        binding.Revoke("test");

        Assert.NotNull(binding.ActorId); // the premise of this test — the actor survives revocation

        var (handler, jwt) = Build(binding);

        var result = await handler.HandleAsync(new IssueTelegramMiniAppTokenCommand(Tenant, "valid"), CancellationToken.None);

        Assert.False(result.IsLinked);
        Assert.Null(jwt.LastActorId);
    }

    private static (IssueTelegramMiniAppTokenHandler Handler, RecordingJwtService Jwt) Build(TelegramIdentityBinding? binding)
    {
        var repository = new FakeTelegramBindingRepository();
        if (binding is not null)
            repository.AddAsync(binding, CancellationToken.None).GetAwaiter().GetResult();

        var jwt = new RecordingJwtService();
        var handler = new IssueTelegramMiniAppTokenHandler(
            new AlwaysValidAuthService(),
            jwt,
            new GetTelegramIdentityBindingHandler(repository));

        return (handler, jwt);
    }

    private sealed class RecordingJwtService : IJwtTokenService
    {
        public PlatformActorId? LastActorId { get; private set; }

        public string IssueMiniAppToken(
            TenantId tenantId, long telegramUserId, string? firstName, string? languageCode, PlatformActorId? actorId)
        {
            LastActorId = actorId;
            return "token";
        }
    }

    private sealed class AlwaysValidAuthService : ITelegramMiniAppAuthService
    {
        public Task<TelegramInitDataValidationResult> ValidateAsync(
            TenantId tenantId, string initData, CancellationToken cancellationToken)
            => Task.FromResult(new TelegramInitDataValidationResult(
                IsValid: true,
                User: new TelegramUserInfo(TelegramUserId, "Оксана", "uk")));
    }
}
