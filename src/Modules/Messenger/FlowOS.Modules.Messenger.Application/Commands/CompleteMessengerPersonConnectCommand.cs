using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Commands;

public sealed record CompleteMessengerPersonConnectCommand(
    TenantId TenantId,
    PlatformActorId ActorId,
    MessengerSurface Surface,
    string Code,
    string RedirectUri);

// The OAuth-callback half of #3708 — everything Settings → «Підключити Facebook/Instagram» needs once
// Meta hands back an authorization code. There is no Pending state to create first (owner decision,
// 2026-08-06): this either produces an Active binding or it throws, and the Web caller's job is only to
// turn that into the settings row's inline error state (AC4).
public sealed class CompleteMessengerPersonConnectHandler
{
    private readonly IMetaOAuthClient _oauth;
    private readonly IMessengerPageConnectionRepository _pages;
    private readonly CreateActiveMessengerIdentityBindingHandler _bind;

    public CompleteMessengerPersonConnectHandler(
        IMetaOAuthClient oauth,
        IMessengerPageConnectionRepository pages,
        CreateActiveMessengerIdentityBindingHandler bind)
    {
        _oauth = oauth;
        _pages = pages;
        _bind = bind;
    }

    public async Task HandleAsync(CompleteMessengerPersonConnectCommand command, CancellationToken cancellationToken)
    {
        // The binding names "the studio Page's MetaPageId" (issue AC2) — resolved from whichever page
        // this tenant already has connected for the surface (#3709), never from anything the OAuth
        // response carries. No connected page means nothing to bind TO, same honesty rule the settings
        // row already applies to Telegram's "studio has no working bot" state.
        var page = await _pages.FindConnectedByTenantAsync(command.TenantId, command.Surface, cancellationToken)
            ?? throw new InvalidOperationException("messenger.page_not_connected");

        var token = await _oauth.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken);
        var profile = await _oauth.GetProfileAsync(token.AccessToken, cancellationToken);

        await _bind.HandleAsync(
            new CreateActiveMessengerIdentityBindingCommand(
                command.TenantId,
                page.PageId,
                profile.Id,
                command.Surface,
                command.ActorId,
                profile.DisplayName,
                profile.LocaleCode),
            cancellationToken);
    }
}
