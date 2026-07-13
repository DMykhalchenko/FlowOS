using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #2591 — Consume() is check-then-act (read ConsumedAtUtc, then write it), so two truly simultaneous
// redemptions of the same code could both pass the in-memory check. The database enforces single-use via
// an xmin concurrency token (TelegramDbContext); this pins the APPLICATION-layer contract that a lost
// race — SaveChangesAsync returning false — is treated exactly like "already consumed", never surfaced
// as an exception from a bot webhook that Telegram will happily redeliver.
public sealed class ConsumeTelegramLinkCodeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 7, 13, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_ValidCode_ReturnsTheClientAndSaves()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var code = TelegramLinkCode.Issue(Tenant, actorId, "code-abc", Now);
        var repository = new FakeLinkCodeRepository(code) { SaveSucceeds = true };
        var handler = new ConsumeTelegramLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var result = await handler.HandleAsync(new ConsumeTelegramLinkCodeCommand(Tenant, "code-abc"), CancellationToken.None);

        Assert.Equal(actorId, result);
    }

    [Fact]
    public async Task Handle_LostConcurrencyRace_ReturnsNull_BindsNobody()
    {
        var code = TelegramLinkCode.Issue(Tenant, new PlatformActorId(Guid.NewGuid()), "code-abc", Now);
        var repository = new FakeLinkCodeRepository(code) { SaveSucceeds = false };
        var handler = new ConsumeTelegramLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var result = await handler.HandleAsync(new ConsumeTelegramLinkCodeCommand(Tenant, "code-abc"), CancellationToken.None);

        Assert.Null(result);
    }

    private sealed class FakeLinkCodeRepository(TelegramLinkCode? seeded) : ITelegramLinkCodeRepository
    {
        public bool SaveSucceeds { get; init; } = true;

        public Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(seeded is not null && seeded.TenantId == tenantId && seeded.Code == code ? seeded : null);

        public Task<TelegramLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<TelegramLinkCode?>(null);

        public Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(SaveSucceeds);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
