using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Feeds;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PractitionerFeedTokenHandlerTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());
    private const FeedKind Kind = FeedKind.PublicCalendar;

    [Fact]
    public async Task Enable_FirstTime_IssuesAndReturnsSubscribeToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var handler = new EnablePractitionerFeedTokenHandler(repository, new FakeFeedTokenGenerator());

        var result = await handler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.SubscribeToken));
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Enable_AlreadyActive_ReturnsAlreadyActiveError()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var handler = new EnablePractitionerFeedTokenHandler(repository, generator);
        await handler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var result = await handler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("practitioner_feed_token.already_active", result.Error);
    }

    [Fact]
    public async Task Enable_AfterDisable_ReactivatesSameRowWithNewToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnablePractitionerFeedTokenHandler(repository, generator);
        var disableHandler = new DisablePractitionerFeedTokenHandler(repository);
        var first = await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);
        await disableHandler.DisableAsync(new DisablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var second = await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.True(second.Success);
        Assert.NotEqual(first.SubscribeToken, second.SubscribeToken);
    }

    [Fact]
    public async Task Regenerate_WhenActive_ReplacesToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnablePractitionerFeedTokenHandler(repository, generator);
        var regenerateHandler = new RegeneratePractitionerFeedTokenHandler(repository, generator);
        var enabled = await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var regenerated = await regenerateHandler.HandleAsync(new RegeneratePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.True(regenerated.Success);
        Assert.NotEqual(enabled.SubscribeToken, regenerated.SubscribeToken);
    }

    [Fact]
    public async Task Regenerate_WhenNeverEnabled_ReturnsCannotRotateError()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var handler = new RegeneratePractitionerFeedTokenHandler(repository, new FakeFeedTokenGenerator());

        var result = await handler.HandleAsync(new RegeneratePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("practitioner_feed_token.cannot_rotate_disabled", result.Error);
    }

    [Fact]
    public async Task Regenerate_WhenDisabled_ReturnsCannotRotateError()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnablePractitionerFeedTokenHandler(repository, generator);
        var disableHandler = new DisablePractitionerFeedTokenHandler(repository);
        var regenerateHandler = new RegeneratePractitionerFeedTokenHandler(repository, generator);
        await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);
        await disableHandler.DisableAsync(new DisablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var result = await regenerateHandler.HandleAsync(new RegeneratePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("practitioner_feed_token.cannot_rotate_disabled", result.Error);
    }

    [Fact]
    public async Task Disable_WhenNeverEnabled_IsANoOp()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var handler = new DisablePractitionerFeedTokenHandler(repository);

        await handler.DisableAsync(new DisablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        Assert.False(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task GetStatus_WhenActive_ReturnsCurrentToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnablePractitionerFeedTokenHandler(repository, generator);
        var queryHandler = new GetPractitionerFeedTokenForActorHandler(repository);
        var enabled = await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var status = await queryHandler.HandleAsync(new GetPractitionerFeedTokenForActorQuery(ActorId, Kind), CancellationToken.None);

        Assert.True(status.IsActive);
        Assert.Equal(enabled.SubscribeToken, status.SubscribeToken);
    }

    [Fact]
    public async Task GetStatus_WhenNeverEnabled_ReportsInactiveWithNoToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var queryHandler = new GetPractitionerFeedTokenForActorHandler(repository);

        var status = await queryHandler.HandleAsync(new GetPractitionerFeedTokenForActorQuery(ActorId, Kind), CancellationToken.None);

        Assert.False(status.IsActive);
        Assert.Null(status.SubscribeToken);
    }

    [Fact]
    public async Task GetStatus_WhenDisabled_ReportsInactiveAndNeverLeaksTheDisabledToken()
    {
        var repository = new FakePractitionerFeedTokenRepository();
        var generator = new FakeFeedTokenGenerator();
        var enableHandler = new EnablePractitionerFeedTokenHandler(repository, generator);
        var disableHandler = new DisablePractitionerFeedTokenHandler(repository);
        var queryHandler = new GetPractitionerFeedTokenForActorHandler(repository);
        await enableHandler.HandleAsync(new EnablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);
        await disableHandler.DisableAsync(new DisablePractitionerFeedTokenCommand(ActorId, Kind), CancellationToken.None);

        var status = await queryHandler.HandleAsync(new GetPractitionerFeedTokenForActorQuery(ActorId, Kind), CancellationToken.None);

        Assert.False(status.IsActive);
        Assert.Null(status.SubscribeToken);
    }
}
