using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Messenger.Application;

// Shared by the per-surface connect tests (#3709) and the Facebook Login for Business connect tests (#10243).
internal sealed class FakeMetaOAuthClient : IMetaOAuthClient
{
    public MetaOAuthTokenResult TokenResult { get; set; } = new("token", 3600);
    public MetaProfileResult ProfileResult { get; set; } = new("id", null, null);
    public IReadOnlyList<MetaPageResult> Pages { get; set; } = [];
    public string? ExchangedCode { get; private set; }
    public string? ExchangedRedirectUri { get; private set; }
    public string? PagesRequestedForToken { get; private set; }
    public IReadOnlyList<string>? GrantedPermissions { get; set; }
    public string? InstagramUsername { get; set; }
    public MetaTokenGrant? TokenGrant { get; set; }

    public Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        ExchangedCode = code;
        ExchangedRedirectUri = redirectUri;
        return Task.FromResult(TokenResult);
    }

    public Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken)
        => Task.FromResult(ProfileResult);

    public Task<IReadOnlyList<MetaPageResult>> GetPagesAsync(string userAccessToken, CancellationToken cancellationToken)
    {
        PagesRequestedForToken = userAccessToken;
        return Task.FromResult(Pages);
    }

    public Task<IReadOnlyList<string>?> GetGrantedPermissionsAsync(string userAccessToken, CancellationToken cancellationToken)
        => Task.FromResult(GrantedPermissions);

    public Task<string?> GetInstagramUsernameAsync(string pageId, string pageAccessToken, CancellationToken cancellationToken)
        => Task.FromResult(InstagramUsername);

    public Task<MetaTokenGrant?> GetTokenGrantAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult(TokenGrant);
}

// Reversible, deterministic stand-in — proves the handler routes through encryption at all
// without depending on DataProtection's real key ring.
internal sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{tenantId.Value}:{plaintext}";

    public string Decrypt(string ciphertext, TenantId tenantId)
    {
        var prefix = $"enc:{tenantId.Value}:";
        return ciphertext.StartsWith(prefix, StringComparison.Ordinal) ? ciphertext[prefix.Length..] : ciphertext;
    }
}

internal sealed class FakeMessengerPageConnectionRepository : IMessengerPageConnectionRepository
{
    public Dictionary<(TenantId, MetaPageId, MessengerSurface), MessengerPageConnection> Existing { get; } = [];
    public List<MessengerPageConnection> Added { get; } = [];

    public Task<MessengerPageConnection?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
        => Task.FromResult(Existing.TryGetValue((tenantId, pageId, surface), out var c) ? c : null);

    public Task<MessengerPageConnection?> FindConnectedByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken)
        => Task.FromResult(Existing.Values.Concat(Added).FirstOrDefault(c =>
            c.TenantId == tenantId && c.Surface == surface && c.Status != MessengerPageConnectionStatus.Disconnected));

    public Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<MessengerPageConnection>>(Existing.Values.Concat(Added)
            .Where(c => c.TenantId == tenantId && c.Surface == surface && c.Status != MessengerPageConnectionStatus.Disconnected)
            .ToList());

    // #3858's inbound-webhook lookup: resolves the tenant FROM the page, so it is deliberately not
    // tenant-scoped. Matches on page+surface across every stored connection.
    public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(
        MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
        => Task.FromResult(Existing
            .Where(e => e.Key.Item2 == pageId && e.Key.Item3 == surface)
            .Select(e => e.Value)
            .FirstOrDefault());

    public Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken)
    {
        Added.Add(connection);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
