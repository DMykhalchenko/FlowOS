// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #4514 — the web side of the reverse flow: a signed-in person names the exact Pending binding a bot
// reply's code carries. Possession of the code is the whole proof.
public sealed class AdoptTelegramBindingHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private const long TelegramUserId = 987654321;

    private static (AdoptTelegramBindingHandler Handler, FakeAdoptionCodeRepository Codes, FakeBindingRepository Bindings)
        CreateHandler()
    {
        var codes = new FakeAdoptionCodeRepository();
        var bindings = new FakeBindingRepository();
        var bind = new BindTelegramIdentityHandler(bindings);
        var handler = new AdoptTelegramBindingHandler(codes, bind, new FakeTimeProvider(Now));
        return (handler, codes, bindings);
    }

    [Fact]
    public async Task Handle_WithAValidCode_ActivatesThePendingBindingForTheCaller()
    {
        var (handler, codes, bindings) = CreateHandler();
        var pending = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, 555, null, null);
        await bindings.AddAsync(pending, CancellationToken.None);
        var code = TelegramBindingAdoptionCode.Issue(Tenant, TelegramUserId, "ABC23456", Now);
        await codes.AddAsync(code, CancellationToken.None);

        var actorId = new PlatformActorId(Guid.NewGuid());
        var result = await handler.HandleAsync(
            new AdoptTelegramBindingCommand(Tenant, "ABC23456", actorId), CancellationToken.None);

        Assert.Equal(TelegramBindingStatus.Active, result.Status);
        Assert.Equal(actorId, result.ActorId);
        Assert.False(code.IsRedeemable(Now));
    }

    [Fact]
    public async Task Handle_WithAnUnknownCode_Refuses()
    {
        var (handler, _, _) = CreateHandler();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new AdoptTelegramBindingCommand(Tenant, "NOSUCHCODE", new PlatformActorId(Guid.NewGuid())),
            CancellationToken.None));

        Assert.Equal("telegram.binding_adoption_code.not_found", ex.Message);
    }

    [Fact]
    public async Task Handle_WithAnAlreadyUsedCode_Refuses()
    {
        var (handler, codes, bindings) = CreateHandler();
        var pending = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, 555, null, null);
        await bindings.AddAsync(pending, CancellationToken.None);
        var code = TelegramBindingAdoptionCode.Issue(Tenant, TelegramUserId, "ABC23456", Now);
        code.Consume(Now);
        await codes.AddAsync(code, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new AdoptTelegramBindingCommand(Tenant, "ABC23456", new PlatformActorId(Guid.NewGuid())),
            CancellationToken.None));

        Assert.Equal("telegram.binding_adoption_code.already_used", ex.Message);
    }

    // A code minted for one tenant's bot must not name a binding in another — the repository scopes
    // FindByCodeAsync by tenant, so a cross-tenant lookup is indistinguishable from "unknown".
    [Fact]
    public async Task Handle_WithACodeIssuedForAnotherTenant_Refuses()
    {
        var (handler, codes, _) = CreateHandler();
        var otherTenant = TenantId.New();
        var code = TelegramBindingAdoptionCode.Issue(otherTenant, TelegramUserId, "ABC23456", Now);
        await codes.AddAsync(code, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new AdoptTelegramBindingCommand(Tenant, "ABC23456", new PlatformActorId(Guid.NewGuid())),
            CancellationToken.None));

        Assert.Equal("telegram.binding_adoption_code.not_found", ex.Message);
    }

    // "Exactly one Pending binding exists, therefore it is you" is deliberately NOT the rule: a binding
    // already Active (someone else — or this same person on a different device — already adopted it)
    // refuses via BindTelegramIdentityHandler's own guard, not by inventing a second write path.
    [Fact]
    public async Task Handle_WhenTheBindingIsAlreadyActive_Refuses()
    {
        var (handler, codes, bindings) = CreateHandler();
        var alreadyActive = TelegramIdentityBinding.CreatePending(Tenant, TelegramUserId, 555, null, null);
        alreadyActive.Activate(new PlatformActorId(Guid.NewGuid()));
        await bindings.AddAsync(alreadyActive, CancellationToken.None);
        var code = TelegramBindingAdoptionCode.Issue(Tenant, TelegramUserId, "ABC23456", Now);
        await codes.AddAsync(code, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new AdoptTelegramBindingCommand(Tenant, "ABC23456", new PlatformActorId(Guid.NewGuid())),
            CancellationToken.None));

        Assert.Equal("telegram.binding.already_active", ex.Message);
    }

    private sealed class FakeAdoptionCodeRepository : ITelegramBindingAdoptionCodeRepository
    {
        private readonly List<TelegramBindingAdoptionCode> _store = [];

        public Task<TelegramBindingAdoptionCode?> FindByCodeAsync(
            TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramBindingAdoptionCode?> FindRedeemableForTelegramUserAsync(
            TenantId tenantId, long telegramUserId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.TelegramUserId == telegramUserId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramBindingAdoptionCode code, CancellationToken cancellationToken)
        {
            _store.Add(code);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeBindingRepository : ITelegramIdentityBindingRepository
    {
        private readonly List<TelegramIdentityBinding> _store = [];

        public Task<TelegramIdentityBinding?> FindAsync(
            TenantId tenantId, long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(b => b.TenantId == tenantId && b.TelegramUserId == telegramUserId));

        public Task<TelegramIdentityBinding?> FindActiveByActorIdAsync(
            TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(b =>
                b.TenantId == tenantId && b.ActorId == actorId && b.Status == TelegramBindingStatus.Active));

        public Task AddAsync(TelegramIdentityBinding binding, CancellationToken cancellationToken)
        {
            _store.Add(binding);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
