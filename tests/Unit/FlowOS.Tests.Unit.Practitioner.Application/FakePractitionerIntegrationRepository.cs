using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerIntegrationRepository : IPractitionerIntegrationRepository
{
    private readonly List<PractitionerIntegration> _store = [];
    public bool SaveChangesCalled { get; private set; }
    public int AddCallCount { get; private set; }

    public Task<PractitionerIntegration?> FindAsync(
        PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(i => i.ActorId == actorId && i.Provider == provider));

    public Task AddAsync(PractitionerIntegration integration, CancellationToken cancellationToken)
    {
        _store.Add(integration);
        AddCallCount++;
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

    public FakeGoogleOAuthClient(Func<string, string, FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> respond)
        => _respond = respond;

    public static FakeGoogleOAuthClient Succeeding(string accessToken = "access-token", string? refreshToken = "refresh-token", int expiresIn = 3600)
        => new((_, _) => new FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn));

    public static FakeGoogleOAuthClient Rejecting()
        => new((_, _) => throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected"));

    public Task<FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> ExchangeCodeAsync(
        string code, string redirectUri, CancellationToken cancellationToken)
        => Task.FromResult(_respond(code, redirectUri));
}

internal sealed class FakePractitionerCredentialEncryptionService : FlowOS.Modules.Practitioner.Application.Security.ICredentialEncryptionService
{
    public string Encrypt(string plaintext, PlatformActorId actorId) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, PlatformActorId actorId) => ciphertext[4..];
}
