// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record CompleteMessengerPageConnectCommand(
    TenantId TenantId,
    MessengerSurface Surface,
    string Code,
    string RedirectUri);

// The OAuth-callback half of #3709 — everything Settings → «Підключити сторінку» needs once Meta hands
// back an authorization code for a studio admin. Mirrors CompleteMessengerPersonConnectHandler's shape
// (#3708): no Pending state, either an active connection is produced or this throws and the Web caller
// turns that into the settings row's inline error (AC-equivalent of #3708's AC4).
//
// Page selection is deliberately the first Page the admin's token can manage (same "first wins"
// simplification MessengerConnectClient already applies to surfaces, #3708) — a studio admin managing
// several Pages picks which one to connect by being the only staff member who consents with that Page's
// access, not via an in-app picker. No design exists yet for a multi-page studio; #3709 open item.
public sealed class CompleteMessengerPageConnectHandler
{
    private readonly IMetaOAuthClient _oauth;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ConnectMessengerPageHandler _connect;

    public CompleteMessengerPageConnectHandler(
        IMetaOAuthClient oauth,
        ICredentialEncryptionService encryption,
        ConnectMessengerPageHandler connect)
    {
        _oauth = oauth;
        _encryption = encryption;
        _connect = connect;
    }

    public async Task HandleAsync(CompleteMessengerPageConnectCommand command, CancellationToken cancellationToken)
    {
        var token = await _oauth.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken);
        var pages = await _oauth.GetPagesAsync(token.AccessToken, cancellationToken);

        var page = pages.Count > 0 ? pages[0] : throw new InvalidOperationException("messenger.no_pages_available");

        // Encrypted here, at the module's own Application boundary — never as plaintext past this point
        // (DEC-064 discipline, #3707 DoD). ConnectMessengerPageCommand's PageAccessToken is ciphertext by
        // the time it reaches persistence; MetaGraphMessengerSender decrypts it symmetrically on send.
        var encryptedToken = _encryption.Encrypt(page.AccessToken, command.TenantId);

        await _connect.HandleAsync(
            new ConnectMessengerPageCommand(command.TenantId, new MetaPageId(page.Id), command.Surface, encryptedToken),
            cancellationToken);
    }
}
