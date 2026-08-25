// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4417).
public sealed class RevokePractitionerIntegrationHandlerTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    private static async Task<(FakePractitionerIntegrationRepository Repository, PractitionerIntegration Integration)> SeedConnectedAsync(
        string? refreshToken = "refresh-token")
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();

        var payload = JsonSerializer.Serialize(new { AccessToken = "access-token", RefreshToken = refreshToken });
        var encryption = new FakePractitionerCredentialEncryptionService();
        integration.MarkConnected(OAuthCredential.From(encryption.Encrypt(payload, ActorId)));

        await repository.AddAsync(integration, CancellationToken.None);
        return (repository, integration);
    }

    [Fact]
    public async Task Revoke_FromConnected_TransitionsToDisconnected_AndClearsCredential_AndRevokesAtGoogle()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
        Assert.Equal(["refresh-token"], oauthClient.RevokedTokens);
        Assert.True(repository.SaveChangesCalled);
    }

    // Prefers the refresh token (revoking it invalidates the whole grant) over the access token.
    [Fact]
    public async Task Revoke_PrefersRefreshTokenOverAccessToken()
    {
        var (repository, _) = await SeedConnectedAsync(refreshToken: "the-refresh-token");
        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(["the-refresh-token"], oauthClient.RevokedTokens);
    }

    // The obligation this handler discharges is "FlowOS no longer holds the credential", not "Google's
    // own bookkeeping is current" — a revoke-at-Google failure must never block the local clear.
    [Fact]
    public async Task Revoke_WhenGoogleRevokeFails_StillClearsLocalCredential()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var oauthClient = FakeGoogleOAuthClient.RevokeFailing();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
        Assert.True(repository.SaveChangesCalled);
    }

    [Fact]
    public async Task Revoke_FromFailed_TransitionsToDisconnected_WithoutCallingGoogle()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        integration.InitiateOAuth();
        integration.MarkOAuthFailed();
        await repository.AddAsync(integration, CancellationToken.None);

        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Empty(oauthClient.RevokedTokens);
    }

    // Idempotent: a redelivered GDPR-erasure sweep event must not throw for an already-revoked record.
    [Fact]
    public async Task Revoke_FromAlreadyDisconnected_IsANoOp()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(integration, CancellationToken.None);

        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Empty(oauthClient.RevokedTokens);
    }

    // #4432 — revoke must clear the integration's calendar sync bookkeeping, not just its OAuth status.
    [Fact]
    public async Task Revoke_FromConnected_DeletesCalendarData()
    {
        var (repository, integration) = await SeedConnectedAsync();
        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal([integration.Id], repository.DeletedCalendarDataFor);
    }

    // A repeated GDPR-erasure sweep over an already-Disconnected integration must still clear any
    // calendar data a prior partial run left behind — the delete does not gate on a status transition.
    [Fact]
    public async Task Revoke_FromAlreadyDisconnected_StillDeletesCalendarData()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var integration = PractitionerIntegration.Create(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(integration, CancellationToken.None);

        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        await handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal([integration.Id], repository.DeletedCalendarDataFor);
    }

    [Fact]
    public async Task Revoke_ForUnknownIntegration_Throws()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var oauthClient = FakeGoogleOAuthClient.Succeeding();
        var handler = new RevokePractitionerIntegrationHandler(
            repository, oauthClient, new FakePractitionerCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RevokePractitionerIntegrationCommand(ActorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None));

        Assert.Equal("practitioner_integration.not_found", ex.Message);
    }
}
