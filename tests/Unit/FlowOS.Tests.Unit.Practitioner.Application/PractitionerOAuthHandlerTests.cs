// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416).
public sealed class PractitionerOAuthHandlerTests
{
    [Fact]
    public async Task Initiate_FirstTime_CreatesAndTransitionsToConnecting()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var handler = new InitiatePractitionerOAuthHandler(repository);
        var actorId = new PlatformActorId(Guid.NewGuid());

        await handler.HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        var integration = await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None);
        Assert.NotNull(integration);
        Assert.Equal(PractitionerIntegrationStatus.Connecting, integration!.Status);
        Assert.Equal(1, repository.AddCallCount);
        Assert.True(repository.SaveChangesCalled);
    }

    // The cross-studio single-record invariant this task exists to prove end-to-end
    // (integration-ownership-blueprint.md "Cross-studio aggregation"): a practitioner who has already
    // initiated from one studio's context (or reconnected) must reuse the SAME row when the command runs
    // again — from any studio context, since the command layer has no studio/tenant parameter at all —
    // never create a second one. Simulates "multiple active StudioCollaborations" by invoking the SAME
    // handler+repository twice with the same actor id, which is exactly what two different studio
    // contexts would do (this module has no per-studio branching in the OAuth path).
    [Fact]
    public async Task Initiate_CalledTwiceForSameActor_DoesNotCreateASecondRecord()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var handler = new InitiatePractitionerOAuthHandler(repository);
        var actorId = new PlatformActorId(Guid.NewGuid());

        await handler.HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);
        var firstId = (await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None))!.Id;

        // Second "studio context" initiates the same practitioner+provider.
        await handler.HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);
        var secondId = (await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None))!.Id;

        Assert.Equal(1, repository.AddCallCount);
        Assert.Equal(firstId, secondId);
    }

    [Fact]
    public async Task Initiate_ForDifferentActors_CreatesSeparateRecords()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var handler = new InitiatePractitionerOAuthHandler(repository);
        var actorA = new PlatformActorId(Guid.NewGuid());
        var actorB = new PlatformActorId(Guid.NewGuid());

        await handler.HandleAsync(new InitiatePractitionerOAuthCommand(actorA, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);
        await handler.HandleAsync(new InitiatePractitionerOAuthCommand(actorB, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        Assert.Equal(2, repository.AddCallCount);
    }

    [Fact]
    public async Task Callback_OnSuccess_TransitionsToConnectedWithEncryptedCredential()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        await new InitiatePractitionerOAuthHandler(repository).HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        var handler = new HandlePractitionerOAuthCallbackHandler(
            repository, FakeGoogleOAuthClient.Succeeding(), new FakePractitionerCredentialEncryptionService());

        await handler.HandleAsync(
            new HandlePractitionerOAuthCallbackCommand(
                actorId, PractitionerIntegrationProvider.GoogleCalendar, "auth-code", ProviderDenied: false, "https://flowos.local/callback"),
            CancellationToken.None);

        var integration = await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None);
        Assert.Equal(PractitionerIntegrationStatus.Connected, integration!.Status);
        Assert.NotNull(integration.Credential);
        // Never the raw token — the FakePractitionerCredentialEncryptionService prefixes with "enc:",
        // proving the handler routed the exchanged tokens through encryption before they ever reached
        // OAuthCredential, not just that SOME string ended up there.
        Assert.StartsWith("enc:", integration.Credential!.Value.EncryptedValue);
    }

    // Callback failure path #1: the provider denied consent (or returned an error query param). Must
    // transition to Failed WITHOUT ever calling the token exchange or leaving a partial credential.
    [Fact]
    public async Task Callback_WhenProviderDenied_TransitionsToFailed_WithNoCredential()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        await new InitiatePractitionerOAuthHandler(repository).HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        // A client that would throw if ever called — proves the denial path short-circuits before exchange.
        var handler = new HandlePractitionerOAuthCallbackHandler(
            repository, FakeGoogleOAuthClient.Rejecting(), new FakePractitionerCredentialEncryptionService());

        await handler.HandleAsync(
            new HandlePractitionerOAuthCallbackCommand(
                actorId, PractitionerIntegrationProvider.GoogleCalendar, Code: null, ProviderDenied: true, "https://flowos.local/callback"),
            CancellationToken.None);

        var integration = await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None);
        Assert.Equal(PractitionerIntegrationStatus.Failed, integration!.Status);
        Assert.Null(integration.Credential);
    }

    // Callback failure path #2: the provider returned no error, but the token exchange itself failed
    // (rejected code, network error). Must ALSO transition to Failed with no partial credential, and
    // must propagate the exchange failure so the endpoint can log it.
    [Fact]
    public async Task Callback_WhenExchangeFails_TransitionsToFailed_WithNoCredential_AndPropagates()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var actorId = new PlatformActorId(Guid.NewGuid());
        await new InitiatePractitionerOAuthHandler(repository).HandleAsync(
            new InitiatePractitionerOAuthCommand(actorId, PractitionerIntegrationProvider.GoogleCalendar), CancellationToken.None);

        var handler = new HandlePractitionerOAuthCallbackHandler(
            repository, FakeGoogleOAuthClient.Rejecting(), new FakePractitionerCredentialEncryptionService());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new HandlePractitionerOAuthCallbackCommand(
                actorId, PractitionerIntegrationProvider.GoogleCalendar, "auth-code", ProviderDenied: false, "https://flowos.local/callback"),
            CancellationToken.None));

        var integration = await repository.FindAsync(actorId, PractitionerIntegrationProvider.GoogleCalendar, CancellationToken.None);
        Assert.Equal(PractitionerIntegrationStatus.Failed, integration!.Status);
        Assert.Null(integration.Credential);
    }

    [Fact]
    public async Task Callback_WithNoMatchingIntegration_ThrowsNotFound()
    {
        var repository = new FakePractitionerIntegrationRepository();
        var handler = new HandlePractitionerOAuthCallbackHandler(
            repository, FakeGoogleOAuthClient.Succeeding(), new FakePractitionerCredentialEncryptionService());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new HandlePractitionerOAuthCallbackCommand(
                new PlatformActorId(Guid.NewGuid()), PractitionerIntegrationProvider.GoogleCalendar,
                "auth-code", ProviderDenied: false, "https://flowos.local/callback"),
            CancellationToken.None));

        Assert.Equal("practitioner_integration.not_found", ex.Message);
    }
}
