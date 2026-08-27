// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001/TRC-INTEGRATIONS-OWNERSHIP-001 (#4417) — the
// GDPR-erasure-triggered half of the revoke flow: PrivacyRequestCompleted (RequestType==AccountDeletion)
// must revoke+delete EVERY PractitionerIntegration record the erased actor holds, across every provider.
public sealed class PractitionerIntegrationGdprErasureHandlerTests
{
    private static readonly PlatformActorId ActorId = new(Guid.NewGuid());

    private static OutboxMessage CompletedMessage(PlatformActorId actorId, PrivacyRequestType requestType) =>
        OutboxMessage.For(
            null,
            typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new PrivacyRequestCompleted(
                actorId, new PrivacyRequestId(Guid.NewGuid()), requestType, "operator@flowos.app", DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private static PractitionerIntegration Connected(PlatformActorId actorId, PractitionerIntegrationProvider provider)
    {
        var integration = PractitionerIntegration.Create(actorId, provider);
        integration.InitiateOAuth();
        var encryption = new StubCredentialEncryptionService();
        integration.MarkConnected(OAuthCredential.From(encryption.Encrypt("{\"AccessToken\":\"a\",\"RefreshToken\":\"r\"}", actorId)));
        return integration;
    }

    [Fact]
    public async Task AccountDeletionCompleted_RevokesEveryIntegration_ForThatActor()
    {
        var repository = new StubIntegrationRepository();
        var integration = Connected(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(integration, CancellationToken.None);

        // A different actor's integration must be untouched — proves the sweep is scoped to the erased
        // actor, not a global revoke.
        var otherActor = new PlatformActorId(Guid.NewGuid());
        var otherIntegration = Connected(otherActor, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(otherIntegration, CancellationToken.None);

        var revoke = new RevokePractitionerIntegrationHandler(
            repository, new StubGoogleOAuthClient(), new StubCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);
        var handler = new PractitionerIntegrationGdprErasureHandler(repository, revoke, NullLogger<PractitionerIntegrationGdprErasureHandler>.Instance);

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.AccountDeletion), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Disconnected, integration.Status);
        Assert.Null(integration.Credential);
        Assert.Equal(PractitionerIntegrationStatus.Connected, otherIntegration.Status);
    }

    // The event fires for BOTH obligations (#3860's terminal pair); a data-export completion must never
    // trigger a revoke — nothing was erased, the practitioner's calendar sync should keep working.
    [Fact]
    public async Task DataExportCompleted_DoesNotRevokeAnything()
    {
        var repository = new StubIntegrationRepository();
        var integration = Connected(ActorId, PractitionerIntegrationProvider.GoogleCalendar);
        await repository.AddAsync(integration, CancellationToken.None);

        var revoke = new RevokePractitionerIntegrationHandler(
            repository, new StubGoogleOAuthClient(), new StubCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);
        var handler = new PractitionerIntegrationGdprErasureHandler(repository, revoke, NullLogger<PractitionerIntegrationGdprErasureHandler>.Instance);

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.Equal(PractitionerIntegrationStatus.Connected, integration.Status);
        Assert.NotNull(integration.Credential);
    }

    // An actor with no PractitionerIntegration record at all (never connected calendar sync) must not
    // throw — the sweep runs for every AccountDeletion regardless of whether this module has anything
    // to clean up for that actor.
    [Fact]
    public async Task AccountDeletionCompleted_ForActorWithNoIntegrations_DoesNothing_AndDoesNotThrow()
    {
        var repository = new StubIntegrationRepository();
        var revoke = new RevokePractitionerIntegrationHandler(
            repository, new StubGoogleOAuthClient(), new StubCredentialEncryptionService(), NullLogger<RevokePractitionerIntegrationHandler>.Instance);
        var handler = new PractitionerIntegrationGdprErasureHandler(repository, revoke, NullLogger<PractitionerIntegrationGdprErasureHandler>.Instance);

        await handler.HandleAsync(CompletedMessage(ActorId, PrivacyRequestType.AccountDeletion), CancellationToken.None);
    }

    private sealed class StubIntegrationRepository : IPractitionerIntegrationRepository
    {
        private readonly List<PractitionerIntegration> _store = [];

        public Task<PractitionerIntegration?> FindAsync(
            PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken cancellationToken)
            => Task.FromResult(_store.FirstOrDefault(i => i.ActorId == actorId && i.Provider == provider));

        public Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<PractitionerIntegration>)_store.Where(i => i.ActorId == actorId).ToList());

        public Task<IReadOnlyList<PractitionerIntegration>> GetAllConnectedAsync(PractitionerIntegrationProvider provider, CancellationToken cancellationToken)
            => Task.FromResult((IReadOnlyList<PractitionerIntegration>)_store
                .Where(i => i.Provider == provider && i.Status == PractitionerIntegrationStatus.Connected)
                .ToList());

        public Task<PractitionerIntegration?> FindByIdAsync(PractitionerIntegrationId id, CancellationToken cancellationToken)
            => Task.FromResult(_store.FirstOrDefault(i => i.Id == id));

        public Task AddAsync(PractitionerIntegration integration, CancellationToken cancellationToken)
        {
            _store.Add(integration);
            return Task.CompletedTask;
        }

        public Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubGoogleOAuthClient : IGoogleOAuthClient
    {
        public Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RevokeAsync(string token, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubCredentialEncryptionService : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext[4..];
    }
}
