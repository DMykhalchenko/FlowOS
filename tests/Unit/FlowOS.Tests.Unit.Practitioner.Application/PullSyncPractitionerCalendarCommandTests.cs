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
    // expiresAt defaults to null — the "no expires_in was returned" shape the pre-#4562 tests wrote, and
    // the one case the resolver deliberately does NOT refresh, so every pre-existing test keeps meaning
    // what it meant.
    private static PractitionerIntegration Connected(
        PlatformActorId actorId, DateTimeOffset? expiresAt = null, string? refreshToken = null)
    {
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        var payload = JsonSerializer.Serialize(new
        {
            AccessToken = "access-token",
            RefreshToken = refreshToken,
            ExpiresAtUtc = expiresAt,
        });
        integration.MarkConnected(OAuthCredential.From(new FakePractitionerCredentialEncryptionService().Encrypt(payload, actorId)));
        return integration;
    }

    [Fact]
    public async Task Prepare_NoConnectedIntegrations_ReturnsEmpty()
    {
        var handler = new PreparePractitionerCalendarPullSyncHandler(
            new FakePractitionerIntegrationRepository(), TestGoogleAccessTokens.For(new FakePractitionerIntegrationRepository()),
            NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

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
            repository, TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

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
            repository, TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Empty(result);
    }

    // #4562 — a refused refresh must DEGRADE, not skip. Skipping is what the old code did for an
    // unreadable credential, and here it would leave the integration Connected forever: Settings keeps
    // saying "connected", the practitioner is never told to reconnect, and every tick repeats the same
    // refused refresh. That silent-stuck state is exactly what #4525 fixed for adapter failures — and
    // this is the one path that never reaches the adapter, so nothing else would have caught it.
    [Fact]
    public async Task Prepare_RefreshRefusedByGoogle_DegradesTheIntegration_RatherThanSkippingIt()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = Connected(actorId, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1), refreshToken: "refresh-token");
        var repository = new FakePractitionerIntegrationRepository();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new PreparePractitionerCalendarPullSyncHandler(
            repository,
            TestGoogleAccessTokens.For(repository, FakeGoogleOAuthClient.Succeeding().RefreshRejecting()),
            NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(PractitionerIntegrationStatus.Degraded, integration.Status);
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Prepare_ExpiredToken_RefreshesItAndReturnsTheFreshOne()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = Connected(actorId, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1), refreshToken: "refresh-token");
        var repository = new FakePractitionerIntegrationRepository();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new PreparePractitionerCalendarPullSyncHandler(
            repository,
            TestGoogleAccessTokens.For(repository, FakeGoogleOAuthClient.Succeeding().RefreshingTo("fresh-access-token")),
            NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Equal("fresh-access-token", Assert.Single(result).AccessToken);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
    }

    // An UNREADABLE credential still skips: it is a data fault on our side, not something a reconnect
    // prompt can honestly be derived from, so it must not be folded into the degrade path above.
    [Fact]
    public async Task Prepare_UnreadableCredential_IsSkipped_WithoutDegrading()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var integration = PractitionerIntegration.Create(actorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        integration.MarkConnected(OAuthCredential.From("enc:not-json"));
        var repository = new FakePractitionerIntegrationRepository();
        await repository.AddAsync(integration, CancellationToken.None);

        var handler = new PreparePractitionerCalendarPullSyncHandler(
            repository, TestGoogleAccessTokens.For(repository), NullLogger<PreparePractitionerCalendarPullSyncHandler>.Instance);

        var result = await handler.HandleAsync(new PreparePractitionerCalendarPullSyncCommand(DateTimeOffset.UtcNow), CancellationToken.None);

        Assert.Empty(result);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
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
