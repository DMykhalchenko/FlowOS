namespace FlowOS.Modules.Messenger.Application.Ports;

public sealed record MetaOAuthTokenResult(string AccessToken, int ExpiresInSeconds);

// Shared by both OAuth flows this adapter serves — the person-binding flow (#3708, exchanges for a
// user access token) and the studio page-connection flow (#3709, exchanges for a page access token via
// GET /me/accounts after the user-token exchange). This client performs only the code→token step; which
// token it hands back and what the caller does with it is that caller's decision, not this adapter's.
public interface IMetaOAuthClient
{
    Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);
}
