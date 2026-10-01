// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6776 — the three Web-layer consumers of events another module raises. The payloads are produced by the same
// serializer call the outbox interceptor uses, so a shape drift in the event fails here and not in production.
public sealed class CollaborationRecommendationOutboxHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Practitioner = PlatformActorId.New();

    private static OutboxMessage Message(object domainEvent) =>
        OutboxMessage.For(Studio, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), DateTimeOffset.UtcNow);

    private static (ServiceProvider Provider, ICollaborationRecommendationRepository Repo) Services()
    {
        var repo = Substitute.For<ICollaborationRecommendationRepository>();
        repo.GetOpenForPairAsync(Arg.Any<Guid>(), Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns([]);
        repo.GetTrackedForRecommenderAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var services = new ServiceCollection();
        services.AddSingleton(repo);
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>));
        services.AddScoped<SupersedeCollaborationRecommendationsHandler>();
        services.AddScoped<AnonymiseCollaborationRecommendationsHandler>();
        return (services.BuildServiceProvider(), repo);
    }

    private static CollaborationInvited Invited() =>
        new(CollaborationId.New(), Studio, Practitioner, PractitionerProfileId.New(), DateTimeOffset.UtcNow);

    private static CollaborationActivated Activated() =>
        new(CollaborationId.New(), Studio, Practitioner, null, DateTimeOffset.UtcNow);

    [Fact]
    public void TheHandlers_SubscribeToTheRealEventTypeNames()
    {
        using var provider = Services().Provider;
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();

        Assert.Equal(typeof(CollaborationInvited).FullName, new CollaborationInvitedSupersedeRecommendationsHandler(scopes).EventType);
        Assert.Equal(typeof(CollaborationActivated).FullName, new CollaborationActivatedSupersedeRecommendationsHandler(scopes).EventType);
        Assert.Equal(typeof(PrivacyRequestCompleted).FullName, new CollaborationRecommendationErasureHandler(scopes).EventType);
    }

    [Fact]
    public async Task Invited_SupersedesTheOpenRecommendationsOfThatPair()
    {
        var (provider, repo) = Services();
        using var _ = provider;
        var handler = new CollaborationInvitedSupersedeRecommendationsHandler(provider.GetRequiredService<IServiceScopeFactory>());

        await handler.HandleAsync(Message(Invited()), CancellationToken.None);

        await repo.Received(1).GetOpenForPairAsync(Studio.Value, Practitioner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Activated_SupersedesTheOpenRecommendationsOfThatPair()
    {
        var (provider, repo) = Services();
        using var _ = provider;
        var handler = new CollaborationActivatedSupersedeRecommendationsHandler(provider.GetRequiredService<IServiceScopeFactory>());

        await handler.HandleAsync(Message(Activated()), CancellationToken.None);

        await repo.Received(1).GetOpenForPairAsync(Studio.Value, Practitioner, Arg.Any<CancellationToken>());
    }

    // A MISSING member deserializes to a default that reads as a real pair; it must throw, not quietly do nothing.
    [Fact]
    public async Task AnUnreadableCollaborationPayload_Throws_InsteadOfSupersedingNothing()
    {
        var (provider, _) = Services();
        using var _ = provider;
        var handler = new CollaborationActivatedSupersedeRecommendationsHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var unreadable = OutboxMessage.For(Studio, typeof(CollaborationActivated).FullName!, "{}", DateTimeOffset.UtcNow);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(unreadable, CancellationToken.None));

        Assert.Equal("outbox.collaboration_pair_unreadable", ex.Message);
    }

    [Fact]
    public async Task AnUnreadableErasurePayload_Throws_InsteadOfSkippingARealDeletion()
    {
        var (provider, _) = Services();
        using var _ = provider;
        var handler = new CollaborationRecommendationErasureHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var unreadable = OutboxMessage.For(null, typeof(PrivacyRequestCompleted).FullName!, "{}", DateTimeOffset.UtcNow);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(unreadable, CancellationToken.None));

        Assert.Equal("outbox.privacy_request_completed_unreadable", ex.Message);
    }

    [Fact]
    public async Task ADataExportCompletion_AnonymisesNothing()
    {
        var (provider, repo) = Services();
        using var _ = provider;
        var handler = new CollaborationRecommendationErasureHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var message = OutboxMessage.For(
            null, typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new { ActorId = new { Value = Practitioner.Value }, RequestType = PrivacyRequestType.DataExport }),
            DateTimeOffset.UtcNow);

        await handler.HandleAsync(message, CancellationToken.None);

        await repo.DidNotReceive().GetTrackedForRecommenderAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountDeletionCompletion_AnonymisesTheErasedActorsRecommendations()
    {
        var (provider, repo) = Services();
        using var _ = provider;
        var handler = new CollaborationRecommendationErasureHandler(provider.GetRequiredService<IServiceScopeFactory>());
        var message = OutboxMessage.For(
            null, typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new { ActorId = new { Value = Practitioner.Value }, RequestType = PrivacyRequestType.AccountDeletion }),
            DateTimeOffset.UtcNow);

        await handler.HandleAsync(message, CancellationToken.None);

        await repo.Received(1).GetTrackedForRecommenderAsync(Practitioner, Arg.Any<CancellationToken>());
    }
}
