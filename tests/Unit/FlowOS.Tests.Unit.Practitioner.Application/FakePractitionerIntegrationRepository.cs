using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerIntegrationRepository : IPractitionerIntegrationRepository
{
    private readonly List<PractitionerIntegration> _store = [];
    public bool SaveChangesCalled { get; private set; }
    public int AddCallCount { get; private set; }
    public List<PractitionerIntegrationId> DeletedCalendarDataFor { get; } = [];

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
        AddCallCount++;
        return Task.CompletedTask;
    }

    public Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken cancellationToken)
    {
        DeletedCalendarDataFor.Add(practitionerIntegrationId);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}

internal sealed class FakeGoogleOAuthClient : FlowOS.Modules.Practitioner.Application.Ports.IGoogleOAuthClient
{
    private readonly Func<string, string, FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> _respond;
    private readonly bool _revokeThrows;

    public List<string> RevokedTokens { get; } = [];

    public FakeGoogleOAuthClient(
        Func<string, string, FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> respond,
        bool revokeThrows = false)
    {
        _respond = respond;
        _revokeThrows = revokeThrows;
    }

    public static FakeGoogleOAuthClient Succeeding(string accessToken = "access-token", string? refreshToken = "refresh-token", int expiresIn = 3600)
        => new((_, _) => new FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn));

    public static FakeGoogleOAuthClient Rejecting()
        => new((_, _) => throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected"));

    public static FakeGoogleOAuthClient RevokeFailing()
        => new((_, _) => throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected"), revokeThrows: true);

    public Task<FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> ExchangeCodeAsync(
        string code, string redirectUri, CancellationToken cancellationToken)
        => Task.FromResult(_respond(code, redirectUri));

    public Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        if (_revokeThrows)
            throw new InvalidOperationException("practitioner.google_oauth_revoke_rejected");

        RevokedTokens.Add(token);
        return Task.CompletedTask;
    }
}

internal sealed class FakePractitionerCredentialEncryptionService : FlowOS.Modules.Practitioner.Application.Security.ICredentialEncryptionService
{
    public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext[4..];
}
