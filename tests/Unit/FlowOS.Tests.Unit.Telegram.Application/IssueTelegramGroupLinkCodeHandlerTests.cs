// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class IssueTelegramGroupLinkCodeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_FirstCall_MintsAFreshRedeemableCode()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var repository = new FakeGroupLinkCodeRepository();
        var handler = new IssueTelegramGroupLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var code = await handler.HandleAsync(new IssueTelegramGroupLinkCodeCommand(Tenant, actorId), CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(code));
        var stored = await repository.FindByCodeAsync(Tenant, code, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.True(stored!.IsRedeemable(Now));
    }

    // #2570's reuse rule, mirrored for the group code: a host who reopens Studio settings must get the
    // SAME live credential back, not a second one — every live code is another chance to leak.
    [Fact]
    public async Task Handle_CalledTwice_ReturnsTheSameCode()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var repository = new FakeGroupLinkCodeRepository();
        var handler = new IssueTelegramGroupLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var first = await handler.HandleAsync(new IssueTelegramGroupLinkCodeCommand(Tenant, actorId), CancellationToken.None);
        var second = await handler.HandleAsync(new IssueTelegramGroupLinkCodeCommand(Tenant, actorId), CancellationToken.None);

        Assert.Equal(first, second);
    }

    private sealed class FakeGroupLinkCodeRepository : ITelegramGroupLinkCodeRepository
    {
        private readonly List<TelegramGroupLinkCode> _store = [];

        public Task<TelegramGroupLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramGroupLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.IssuedByActorId == actorId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramGroupLinkCode linkCode, CancellationToken cancellationToken)
        {
            _store.Add(linkCode);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
