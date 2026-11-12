// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record CompleteMetaBusinessConnectCommand(TenantId TenantId, string Code, string RedirectUri);

// Meta v2 L2 (#10243, meta-integration-v2.md §3.4) — the space's one connect for «Facebook та Instagram». Unlike the per-surface connect
// (#3709) the person picks the Page in Facebook Login for Business, and one consent yields both surfaces: the Facebook Page, and the
// Instagram professional account linked to it when there is one. The token may be a business system-user token (the portfolio's, not the
// admin's); which one it is gets recorded so the space can be told whether the connection outlives the person who made it.
//
// The chosen Page is the first one the token returns: the dialog itself is where the person chooses, so a token normally carries exactly the
// Page they ticked. A person who ticks several gets the first — «Обрати іншу сторінку» on the sheet is a new consent, not an in-app picker.
public sealed class CompleteMetaBusinessConnectHandler
{
    private readonly IMetaOAuthClient _oauth;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ConnectMessengerPageHandler _connect;
    private readonly IMessengerPageConnectionRepository _connections;
    private readonly TimeProvider _clock;

    public CompleteMetaBusinessConnectHandler(
        IMetaOAuthClient oauth,
        ICredentialEncryptionService encryption,
        ConnectMessengerPageHandler connect,
        IMessengerPageConnectionRepository connections,
        TimeProvider clock)
    {
        _oauth = oauth;
        _encryption = encryption;
        _connect = connect;
        _connections = connections;
        _clock = clock;
    }

    public async Task HandleAsync(CompleteMetaBusinessConnectCommand command, CancellationToken cancellationToken)
    {
        var token = await _oauth.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken);
        var pages = await _oauth.GetPagesAsync(token.AccessToken, cancellationToken);

        if (pages.Count == 0)
            throw new InvalidOperationException(await MetaNoPagesCause.ResolveAsync(_oauth, token.AccessToken, cancellationToken));

        var page = pages[0];
        var grantRead = _oauth.GetTokenGrantAsync(token.AccessToken, cancellationToken);
        var instagramRead = _oauth.GetInstagramUsernameAsync(page.Id, page.AccessToken, cancellationToken);
        await Task.WhenAll(grantRead, instagramRead);
        var grant = await grantRead ?? MetaTokenGrant.User;
        var instagram = await instagramRead;
        var pageId = new MetaPageId(page.Id);

        // Encrypted at this boundary, as in #3709 — the plaintext Page token goes no further.
        var encryptedToken = _encryption.Encrypt(page.AccessToken, command.TenantId);

        await _connect.HandleAsync(
            new ConnectMessengerPageCommand(command.TenantId, pageId, MessengerSurface.Facebook, encryptedToken, null, page.Name, grant),
            cancellationToken);

        if (instagram is not null)
        {
            await _connect.HandleAsync(
                new ConnectMessengerPageCommand(command.TenantId, pageId, MessengerSurface.Instagram, encryptedToken, instagram, page.Name, grant),
                cancellationToken);
            return;
        }

        // The chosen Page has no Instagram account: an Instagram connection left over from ANOTHER Page would go on answering for this space.
        var stale = (await _connections.ListLiveByTenantAsync(command.TenantId, MessengerSurface.Instagram, cancellationToken))
            .Where(c => c.PageId != pageId)
            .ToList();
        foreach (var connection in stale)
            connection.Disconnect(_clock.GetUtcNow());
        if (stale.Count > 0)
            await _connections.SaveChangesAsync(cancellationToken);
    }
}
