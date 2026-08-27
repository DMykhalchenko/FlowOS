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
    private Func<string, FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult>? _refresh;

    public List<string> RevokedTokens { get; } = [];

    // #4562 — what the refresh grant was actually presented, so a test can assert the STORED refresh
    // token was sent rather than merely that some refresh happened.
    public List<string> RefreshedWith { get; } = [];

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

    // #4562 — a refresh grant answers with a new access token and, normally, NO refresh token: Google
    // returns one only when it rotates the grant. The default here mirrors that, because a fake that
    // always hands back a refresh token would hide the exact bug of overwriting the stored one with null.
    public FakeGoogleOAuthClient RefreshingTo(string accessToken, string? refreshToken = null, int expiresIn = 3600)
    {
        _refresh = _ => new FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult(accessToken, refreshToken, expiresIn);
        return this;
    }

    public FakeGoogleOAuthClient RefreshRejecting()
    {
        _refresh = _ => throw new InvalidOperationException("practitioner.google_oauth_refresh_rejected");
        return this;
    }

    public static FakeGoogleOAuthClient RevokeFailing()
        => new((_, _) => throw new InvalidOperationException("practitioner.google_oauth_exchange_rejected"), revokeThrows: true);

    public Task<FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> ExchangeCodeAsync(
        string code, string redirectUri, CancellationToken cancellationToken)
        => Task.FromResult(_respond(code, redirectUri));

    public Task<FlowOS.Modules.Practitioner.Application.Ports.GoogleOAuthTokenResult> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken)
    {
        RefreshedWith.Add(refreshToken);

        // No configured behaviour means the test did not expect a refresh at all — say so loudly rather
        // than answering with a plausible token, which would let a test that silently refreshes on every
        // call still pass.
        if (_refresh is null)
            throw new InvalidOperationException("FakeGoogleOAuthClient: RefreshAsync called but no refresh behaviour was configured.");

        return Task.FromResult(_refresh(refreshToken));
    }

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

// #4562 — every credential read path now goes through PractitionerGoogleAccessTokens, so the tests build
// one instead of handing an encryption service straight to a handler. The OAuth client defaults to a fake
// with NO refresh behaviour configured, which THROWS if a refresh is attempted: that is deliberate, so a
// test asserting the non-expired path fails loudly if the resolver ever starts refreshing unconditionally.
internal static class TestGoogleAccessTokens
{
    public static FlowOS.Modules.Practitioner.Application.Integrations.PractitionerGoogleAccessTokens For(
        FakePractitionerIntegrationRepository integrations,
        FakeGoogleOAuthClient? oauth = null)
        => new(
            new FakePractitionerCredentialEncryptionService(),
            oauth ?? FakeGoogleOAuthClient.Succeeding(),
            integrations,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<
                FlowOS.Modules.Practitioner.Application.Integrations.PractitionerGoogleAccessTokens>.Instance);
}
