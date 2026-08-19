// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public sealed class IssueTelegramMiniAppTokenHandler
{
    private readonly ITelegramMiniAppAuthService _authService;
    private readonly IJwtTokenService _jwtService;
    private readonly GetTelegramIdentityBindingHandler _getBinding;

    public IssueTelegramMiniAppTokenHandler(
        ITelegramMiniAppAuthService authService,
        IJwtTokenService jwtService,
        GetTelegramIdentityBindingHandler getBinding)
    {
        _authService = authService;
        _jwtService = jwtService;
        _getBinding = getBinding;
    }

    public async Task<IssueTelegramMiniAppTokenResult> HandleAsync(
        IssueTelegramMiniAppTokenCommand command,
        CancellationToken cancellationToken)
    {
        var validation = await _authService.ValidateAsync(
            command.TenantId, command.InitData, cancellationToken);

        if (!validation.IsValid || validation.User is null)
            return new IssueTelegramMiniAppTokenResult(IsValid: false, Token: null, IsLinked: false);

        var user = validation.User;

        var binding = await _getBinding.HandleAsync(
            new GetTelegramIdentityBindingQuery(command.TenantId, user.TelegramUserId),
            cancellationToken);

        var isLinked = binding is { Status: TelegramBindingStatus.Active, ActorId: not null };

        // #3016 — the actor rides in the token ONLY for an active binding. Reusing the same condition
        // that produces isLinked is deliberate: two conditions that must agree eventually stop agreeing,
        // and the one that decides identity is the one that must not drift. A Pending or Revoked binding
        // may still carry an ActorId, so `ActorId is not null` alone would hand a revoked account a key.
        var token = _jwtService.IssueMiniAppToken(
            command.TenantId,
            user.TelegramUserId,
            user.FirstName,
            user.LanguageCode,
            isLinked ? binding!.ActorId : null);

        return new IssueTelegramMiniAppTokenResult(IsValid: true, Token: token, IsLinked: isLinked);
    }
}
