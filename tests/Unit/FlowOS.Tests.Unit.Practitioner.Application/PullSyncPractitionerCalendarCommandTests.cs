// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4435).
public sealed class PullSyncPractitionerCalendarCommandTests
{
    private static PractitionerIntegration Connected(PlatformActorId actorId)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token" });
        integration.MarkConnected(OAuthCredential.From(new FakePractitionerCredentialEncryptionService().Encrypt(payload, actorId)));
        return integration;
    }

    [Fact]
    public async Task Prepare_NoConnectedIntegrations_ReturnsEmpty()
    {
        var handler = new PreparePractitionerCalendarPullSyncHandler(
            new FakePractitionerIntegrationRepository(), new FakePractitionerCredentialEncryptionService(),
            NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Prepare_ConnectedIntegration_ReturnsTargetWithDecryptedAccessToken()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = Connected(actorId);
        var repository = new FakePractitionerIntegrationRepository();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new PreparePractitionerCalendarPullSyncHandler(
            repository, new FakePractitionerCredentialEncryptionService(), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(), CancellationToken.None);

        var target = Assert.Single(result);
        Assert.Equal(integration.Id, target.IntegrationId);
        Assert.Equal(actorId, target.ActorId);
        Assert.Equal("access-token", target.AccessToken);
    }

    // Degraded is excluded from pull sync (unlike push sync's Connected-or-Degraded attempt-worthy set)
    // — a recurring poll against a token already known to be failing just repeats the same failure.
    [Fact]
    public async Task Prepare_DegradedIntegration_IsExcluded()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = Connected(actorId);
        // Degraded requires Syncing first per the aggregate's own state machine.
        integration.StartSync();
        integration.MarkDegraded(IntegrationFailureReason.ProviderError);
        var repository = new FakePractitionerIntegrationRepository();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new PreparePractitionerCalendarPullSyncHandler(
            repository, new FakePractitionerCredentialEncryptionService(), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Complete_ReplacesTheWindow_NotANaiveAppend()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integrationId = PractitionerIntegrationId.New();
        var records = new FakePractitionerCalendarBusyBlockRepository();
        var windowStart = DateTimeOffset.UtcNow;
        var windowEnd = windowStart.AddDays(30);

        // Seed a stale block from a previous run, inside the window, that the fresh set no longer reports.
        records.Seed(PractitionerCalendarBusyBlock.Create(actorId, integrationId, windowStart.AddDays(1), windowStart.AddDays(1).AddHours(1), windowStart));

        var handler = new CompletePractitionerCalendarPullSyncHandler(records);
        var fresh = new List<PractitionerCalendarBusyRange> { new(windowStart.AddDays(2), windowStart.AddDays(2).AddHours(1)) };

        await handler.HandleAsync(
            new CompletePractitionerCalendarPullSyncCommand(integrationId, actorId, windowStart, windowEnd, fresh), CancellationToken.None);

        var block = Assert.Single(records.All);
        Assert.Equal(windowStart.AddDays(2), block.StartUtc);
        Assert.True(records.SaveChangesCalled);
    }

    [Fact]
    public async Task Complete_NoFreshBlocks_ClearsAnyStaleOnesInWindow()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integrationId = PractitionerIntegrationId.New();
        var records = new FakePractitionerCalendarBusyBlockRepository();
        var windowStart = DateTimeOffset.UtcNow;
        var windowEnd = windowStart.AddDays(30);
        records.Seed(PractitionerCalendarBusyBlock.Create(actorId, integrationId, windowStart.AddDays(1), windowStart.AddDays(1).AddHours(1), windowStart));

        var handler = new CompletePractitionerCalendarPullSyncHandler(records);

        await handler.HandleAsync(
            new CompletePractitionerCalendarPullSyncCommand(integrationId, actorId, windowStart, windowEnd, []), CancellationToken.None);

        Assert.Empty(records.All);
    }

    [Fact]
    public async Task GetBusyBlocksQuery_ReturnsOnlyStartAndEnd_ForTheGivenActorAndWindow()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var otherActor = new PlatformActorId(Guid.NewGuid());
        var integrationId = PractitionerIntegrationId.New();
        var repository = new FakePractitionerCalendarBusyBlockRepository();
        var now = DateTimeOffset.UtcNow;
        repository.Seed(PractitionerCalendarBusyBlock.Create(actorId, integrationId, now.AddHours(1), now.AddHours(2), now));
        repository.Seed(PractitionerCalendarBusyBlock.Create(otherActor, integrationId, now.AddHours(1), now.AddHours(2), now));

        var handler = new GetPractitionerCalendarBusyBlocksHandler(repository);

        var result = await handler.HandleAsync(
            new GetPractitionerCalendarBusyBlocksQuery(actorId, now, now.AddDays(1)), CancellationToken.None);

        var range = Assert.Single(result);
        Assert.Equal(now.AddHours(1), range.Start);
        Assert.Equal(now.AddHours(2), range.End);
    }
}
