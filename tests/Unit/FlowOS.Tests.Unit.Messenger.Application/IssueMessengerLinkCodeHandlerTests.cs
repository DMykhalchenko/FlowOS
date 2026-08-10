using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// #3858 — mirrors the reasoning IssueTelegramLinkCodeHandler documents (#2570): a live credential per
// settings-row render is a pile of live credentials, so a still-redeemable code is reused rather than
// minting a fresh one every time.
public sealed class IssueMessengerLinkCodeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 8, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_NoExistingCode_IssuesAndPersistsANewOne()
    {
        var repository = new FakeLinkCodeRepository();
        var handler = new IssueMessengerLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var code = await handler.HandleAsync(
            new IssueMessengerLinkCodeCommand(Tenant, Actor, MessengerSurface.Facebook), CancellationToken.None);

        Assert.NotEmpty(code);
        Assert.Single(repository.Added);
    }

    [Fact]
    public async Task Handle_RedeemableCodeAlreadyExists_ReusesIt_DoesNotMintAnother()
    {
        var existing = MessengerLinkCode.Issue(Tenant, Actor, MessengerSurface.Facebook, "existing-code", Now);
        var repository = new FakeLinkCodeRepository(existing);
        var handler = new IssueMessengerLinkCodeHandler(repository, new FakeTimeProvider(Now));

        var code = await handler.HandleAsync(
            new IssueMessengerLinkCodeCommand(Tenant, Actor, MessengerSurface.Facebook), CancellationToken.None);

        Assert.Equal("existing-code", code);
        Assert.Empty(repository.Added);
    }

    private sealed class FakeLinkCodeRepository(MessengerLinkCode? redeemable = null) : IMessengerLinkCodeRepository
    {
        public List<MessengerLinkCode> Added { get; } = [];

        public Task<MessengerLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult<MessengerLinkCode?>(null);

        public Task<MessengerLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(redeemable);

        public Task AddAsync(MessengerLinkCode linkCode, CancellationToken cancellationToken)
        {
            Added.Add(linkCode);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
