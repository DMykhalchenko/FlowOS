using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Feeds;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application;

public sealed class TenantFeedTokenHandlerTests
{
    private static readonly TenantId TestTenantId = new(Guid.NewGuid());
    private const FeedKind Kind = FeedKind.PublicCalendar;

    [Fact]
    public async Task Enable_FirstTime_IssuesAndReturnsSubscribeToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var handler = new EnableTenantFeedTokenHandler(repository, new FakeFeedTokenGenerator());

        var result = await handler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.SubscribeToken));
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Enable_AlreadyActive_ReturnsAlreadyActiveError()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var handler = new EnableTenantFeedTokenHandler(repository, generator);
        await handler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var result = await handler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("tenant_feed_token.already_active", result.Error);
    }

    [Fact]
    public async Task Enable_AfterDisable_ReactivatesSameRowWithNewToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnableTenantFeedTokenHandler(repository, generator);
        var disableHandler = new DisableTenantFeedTokenHandler(repository);
        var first = await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);
        await disableHandler.DisableAsync(new DisableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var second = await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.True(second.Success);
        Assert.NotEqual(first.SubscribeToken, second.SubscribeToken);
    }

    [Fact]
    public async Task Regenerate_WhenActive_ReplacesToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnableTenantFeedTokenHandler(repository, generator);
        var regenerateHandler = new RegenerateTenantFeedTokenHandler(repository, generator);
        var enabled = await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var regenerated = await regenerateHandler.HandleAsync(new RegenerateTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.True(regenerated.Success);
        Assert.NotEqual(enabled.SubscribeToken, regenerated.SubscribeToken);
    }

    [Fact]
    public async Task Regenerate_WhenNeverEnabled_ReturnsCannotRotateError()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var handler = new RegenerateTenantFeedTokenHandler(repository, new FakeFeedTokenGenerator());

        var result = await handler.HandleAsync(new RegenerateTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("tenant_feed_token.cannot_rotate_disabled", result.Error);
    }

    [Fact]
    public async Task Disable_WhenNeverEnabled_IsANoOp()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var handler = new DisableTenantFeedTokenHandler(repository);

        await handler.DisableAsync(new DisableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task GetStatus_WhenActive_ReturnsCurrentToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnableTenantFeedTokenHandler(repository, generator);
        var queryHandler = new GetTenantFeedTokenForActorHandler(repository);
        var enabled = await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var status = await queryHandler.HandleAsync(new GetTenantFeedTokenForActorQuery(TestTenantId, Kind), CancellationToken.None);

        Assert.True(status.IsActive);
        Assert.Equal(enabled.SubscribeToken, status.SubscribeToken);
    }

    [Fact]
    public async Task GetStatus_WhenDisabled_ReportsInactiveAndNeverLeaksTheDisabledToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnableTenantFeedTokenHandler(repository, generator);
        var disableHandler = new DisableTenantFeedTokenHandler(repository);
        var queryHandler = new GetTenantFeedTokenForActorHandler(repository);
        await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);
        await disableHandler.DisableAsync(new DisableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var status = await queryHandler.HandleAsync(new GetTenantFeedTokenForActorQuery(TestTenantId, Kind), CancellationToken.None);

        Assert.False(status.IsActive);
        Assert.Null(status.SubscribeToken);
    }

    // Tenant isolation — a different tenant's token is never returned for this one, matching
    // the module's own tenant-scoped invariant (INV-INT-007..009's tenant variant).
    [Fact]
    public async Task GetStatus_ForADifferentTenant_NeverSeesAnotherTenantsToken()
    {
        var repository = new FakeTenantFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnableTenantFeedTokenHandler(repository, generator);
        await enableHandler.HandleAsync(new EnableTenantFeedTokenCommand(TestTenantId, Kind), CancellationToken.None);

        var otherTenant = new TenantId(Guid.NewGuid());
        var queryHandler = new GetTenantFeedTokenForActorHandler(repository);
        var status = await queryHandler.HandleAsync(new GetTenantFeedTokenForActorQuery(otherTenant, Kind), CancellationToken.None);

        Assert.False(status.IsActive);
        Assert.Null(status.SubscribeToken);
    }
}
