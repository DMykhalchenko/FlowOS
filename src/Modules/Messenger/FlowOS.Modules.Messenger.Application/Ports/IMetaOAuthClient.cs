namespace FlowOS.Modules.Messenger.Application.Ports;

public sealed record MetaOAuthTokenResult(string AccessToken, int ExpiresInSeconds);

// id is the Graph API identifier returned for the token's context — a plain Meta user id for a user
// access token. #3708 open question (see CompleteMessengerPersonConnectCommand): the Messenger Send API
// addresses a PAGE-SCOPED id, which Meta only guarantees once the app's Messenger OAuth config
// (config_id / business login) is set up against a connected Page — not yet possible with empty redirect
// URIs (issue #3708 description). Until that live verification happens, this id is the best available
// identifier from a standard OAuth login and is stored as-is; it may need to be re-resolved once a real
// Page is connected (#3709) and the exact page-scoped-id endpoint is confirmed against Meta's docs.
public sealed record MetaProfileResult(string Id, string? DisplayName, string? LocaleCode);

// Shared by both OAuth flows this adapter serves — the person-binding flow (#3708, exchanges for a
// user access token) and the studio page-connection flow (#3709, exchanges for a page access token via
// GET /me/accounts after the user-token exchange). This client performs only the code→token step; which
// token it hands back and what the caller does with it is that caller's decision, not this adapter's.
public interface IMetaOAuthClient
{
    Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    // GET /me on behalf of the exchanged user access token — the standard, always-available Graph
    // profile read (no incremental scope beyond public_profile). See MetaProfileResult for why its `Id`
    // is not necessarily the Send API's page-scoped id.
    Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken);
}
