using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramBindingCommandsTests
{
    private static readonly TenantId TenantA = TenantId.New();
    private static readonly TenantId TenantB = TenantId.New();
    private const long UserId = 999L;

    [Fact]
    public async Task Bind_NewUser_CreatesPendingBinding()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = new BindTelegramIdentityHandler(repo);

        var result = await handler.HandleAsync(
            new BindTelegramIdentityCommand(TenantA, UserId, TelegramChatId: null, ActorId: null, DisplayName: null, LanguageCode: null),
            CancellationToken.None);

        Assert.Equal(TelegramBindingStatus.Pending, result.Status);
        Assert.Null(result.ActorId);
    }

    [Fact]
    public async Task Bind_WithActorId_CreatesActiveBinding()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());

        var result = await handler.HandleAsync(
            new BindTelegramIdentityCommand(TenantA, UserId, TelegramChatId: null, ActorId: actorId, DisplayName: null, LanguageCode: null),
            CancellationToken.None);

        Assert.Equal(TelegramBindingStatus.Active, result.Status);
        Assert.Equal(actorId, result.ActorId);
    }

    [Fact]
    public async Task Bind_ExistingActiveBinding_ThrowsAlreadyActive()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = new BindTelegramIdentityHandler(repo);
        await handler.HandleAsync(
            new BindTelegramIdentityCommand(TenantA, UserId, null, new PlatformActorId(Guid.NewGuid()), null, null),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new BindTelegramIdentityCommand(TenantA, UserId, null, new PlatformActorId(Guid.NewGuid()), null, null),
            CancellationToken.None));
    }

    [Fact]
    public async Task Revoke_ExistingBinding_Succeeds()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var revoke = new RevokeTelegramBindingHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(TenantA, UserId, null, null, null, null), CancellationToken.None);

        await revoke.HandleAsync(new RevokeTelegramBindingCommand(TenantA, UserId, "test"), CancellationToken.None);

        var query = new GetTelegramIdentityBindingHandler(repo);
        var result = await query.HandleAsync(new GetTelegramIdentityBindingQuery(TenantA, UserId), CancellationToken.None);
        Assert.Equal(TelegramBindingStatus.Revoked, result!.Status);
    }

    [Fact]
    public async Task Revoke_NotFound_ThrowsNotFound()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = new RevokeTelegramBindingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new RevokeTelegramBindingCommand(TenantA, UserId, "reason"), CancellationToken.None));
    }

    [Fact]
    public async Task GetBinding_DefaultTenant_ThrowsTenantRequired()
    {
        var repo = new FakeTelegramBindingRepository();
        var handler = new GetTelegramIdentityBindingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GetTelegramIdentityBindingQuery(default, UserId), CancellationToken.None));
    }

    [Fact]
    public async Task CrossTenantIsolation_TenantA_DoesNotSeeBindingFromTenantB()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(TenantB, UserId, null, null, null, null), CancellationToken.None);

        var query = new GetTelegramIdentityBindingHandler(repo);
        var result = await query.HandleAsync(new GetTelegramIdentityBindingQuery(TenantA, UserId), CancellationToken.None);

        Assert.Null(result);
    }
}
