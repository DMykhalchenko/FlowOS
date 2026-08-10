using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// Mirrors ConsumeTelegramLinkCodeHandlerTests exactly (#3858). Consume() is check-then-act, so the
// database enforces single-use via an xmin token (MessengerDbContext); this pins the application-layer
// contract that a lost race — SaveChangesAsync returning false — is treated exactly like "already
// consumed", never surfaced as an exception from an inbound webhook Meta will happily redeliver.
public sealed class ConsumeMessengerLinkCodeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_ValidCode_ReturnsTheActorAndSaves()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var code = MessengerLinkCode.Issue(Tenant, actorId, MessengerSurface.Facebook, "code-abc", Now);
        var repository = new FakeLinkCodeRepository(code) { SaveSucceeds = true };
        var handler = new ConsumeMessengerLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var result = await handler.HandleAsync(new ConsumeMessengerLinkCodeCommand(Tenant, "code-abc"), CancellationToken.None);

        Assert.Equal(actorId, result);
    }

    [Fact]
    public async Task Handle_LostConcurrencyRace_ReturnsNull_BindsNobody()
    {
        var code = MessengerLinkCode.Issue(Tenant, new PlatformActorId(Guid.NewGuid()), MessengerSurface.Facebook, "code-abc", Now);
        var repository = new FakeLinkCodeRepository(code) { SaveSucceeds = false };
        var handler = new ConsumeMessengerLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var result = await handler.HandleAsync(new ConsumeMessengerLinkCodeCommand(Tenant, "code-abc"), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Handle_UnknownCode_ReturnsNull()
    {
        var repository = new FakeLinkCodeRepository(null);
        var handler = new ConsumeMessengerLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var result = await handler.HandleAsync(new ConsumeMessengerLinkCodeCommand(Tenant, "garbage"), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Handle_ExpiredCode_ReturnsNull()
    {
        var code = MessengerLinkCode.Issue(Tenant, new PlatformActorId(Guid.NewGuid()), MessengerSurface.Facebook, "code-abc", Now);
        var repository = new FakeLinkCodeRepository(code);
        var tooLate = Now.Add(MessengerLinkCode.Lifetime).AddSeconds(1);
        var handler = new ConsumeMessengerLinkCodeHandler(repository, new FakeTimeProvider(tooLate));

        var result = await handler.HandleAsync(new ConsumeMessengerLinkCodeCommand(Tenant, "code-abc"), CancellationToken.None);

        Assert.Null(result);
    }

    private sealed class FakeLinkCodeRepository(MessengerLinkCode? seeded) : IMessengerLinkCodeRepository
    {
        public bool SaveSucceeds { get; init; } = true;

        public Task<MessengerLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(seeded is not null && seeded.TenantId == tenantId && seeded.Code == code ? seeded : null);

        public Task<MessengerLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult<MessengerLinkCode?>(null);

        public Task AddAsync(MessengerLinkCode linkCode, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(SaveSucceeds);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
