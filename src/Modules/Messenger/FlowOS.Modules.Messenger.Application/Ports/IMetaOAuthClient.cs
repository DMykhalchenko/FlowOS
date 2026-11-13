// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Ports;

public sealed record MetaOAuthTokenResult(string AccessToken, int ExpiresInSeconds);

// id is the Graph API identifier returned for the token's context — a plain Meta user id for a user
// access token. #3854 resolved the #3708 open question this comment used to pose: this id is NEVER the
// Messenger Send API's page-scoped id (PSID). Meta's own docs confirm a PSID only exists once the person
// has messaged the studio's Page first — no OAuth login, however configured, can produce one. See
// docs/architecture/messenger-identity-binding.md. GetProfileAsync below currently has no caller: the
// flow that used to call it (#3708) has been removed for exactly this reason.
public sealed record MetaProfileResult(string Id, string? DisplayName, string? LocaleCode);

// GET /me/accounts on behalf of an exchanged user access token — the Pages a studio admin manages,
// each with its own page-scoped access token (#3709). Requires the pages_show_list scope on the user
// token that produced it; an empty list means the admin granted consent but manages no Page.
public sealed record MetaPageResult(string Id, string Name, string AccessToken);

// Shared by both OAuth flows this adapter serves — the (now-retired) person-binding flow and the studio
// page-connection flow (#3709, exchanges for a page access token via GET /me/accounts after the
// user-token exchange). This client performs only the code→token step; which token it hands back and
// what the caller does with it is that caller's decision, not this adapter's.
public interface IMetaOAuthClient
{
    Task<MetaOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    // GET /me on behalf of the exchanged user access token — the standard, always-available Graph
    // profile read (no incremental scope beyond public_profile). See MetaProfileResult: its `Id` is
    // never the Send API's page-scoped id, which is why this method currently has no caller.
    Task<MetaProfileResult> GetProfileAsync(string userAccessToken, CancellationToken cancellationToken);

    // #3709 — the Pages the consenting admin manages, each carrying its own page access token.
    Task<IReadOnlyList<MetaPageResult>> GetPagesAsync(string userAccessToken, CancellationToken cancellationToken);

    // Meta v2 L0 (#10247) — the permissions the token actually carries, as the names Meta marks `granted`. Null when Meta could not be read:
    // an unreadable answer is not «nothing granted», so the caller must not turn it into a cause.
    Task<IReadOnlyList<string>?> GetGrantedPermissionsAsync(string userAccessToken, CancellationToken cancellationToken);

    // Meta v2 L0 (#10247) — the @username of the Instagram professional account linked to a Page, read with the Page's own token. Null when
    // none is linked or Meta refuses: the connection is complete without it, ig.me links just stay unavailable (#3858).
    Task<string?> GetInstagramUsernameAsync(string pageId, string pageAccessToken, CancellationToken cancellationToken);

    // Meta v2 L2 (#10243) — whose authority an exchanged token carries: a person's (User) or the space's business portfolio's system user
    // (Facebook Login for Business with a system-user configuration). Null when Meta could not say; the caller records that as a user grant,
    // the weaker claim, rather than promising a token that survives the admin.
    Task<MetaTokenGrant?> GetTokenGrantAsync(string accessToken, CancellationToken cancellationToken);
}
