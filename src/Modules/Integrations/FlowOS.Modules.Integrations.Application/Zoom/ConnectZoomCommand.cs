// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// The Web endpoint has already checked the OAuth `state`; this takes the authorisation code Zoom sent back.
public sealed record ConnectZoomCommand(PlatformActorId ActorId, string Code, string RedirectUri, DateTimeOffset Now);

public sealed class ConnectZoomHandler
{
    private readonly IZoomApiClient _api;
    private readonly IZoomConnectionRepository _connections;
    private readonly IPersonCredentialEncryptionService _encryption;

    public ConnectZoomHandler(IZoomApiClient api, IZoomConnectionRepository connections, IPersonCredentialEncryptionService encryption)
    {
        _api = api;
        _connections = connections;
        _encryption = encryption;
    }

    public async Task<ZoomPlan> HandleAsync(ConnectZoomCommand command, CancellationToken cancellationToken)
    {
        ZoomTokens tokens;
        ZoomAccount account;
        try
        {
            tokens = await _api.ExchangeCodeAsync(command.Code, command.RedirectUri, cancellationToken).ConfigureAwait(false);
            account = await _api.GetAccountAsync(tokens.AccessToken, cancellationToken).ConfigureAwait(false);
        }
        catch (ZoomApiException ex) when (ex.Failure is ZoomApiFailure.Refused or ZoomApiFailure.Unauthorized)
        {
            throw new InvalidOperationException(ZoomErrors.AuthorizationRefused, ex);
        }

        var plan = ZoomPlanMapper.FromZoomType(account.PlanType);
        var connection = await _connections.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (connection is null)
        {
            connection = ZoomConnection.Create(command.ActorId, command.Now);
            await _connections.AddAsync(connection, cancellationToken).ConfigureAwait(false);
        }

        connection.Connect(
            account.UserId,
            plan,
            _encryption.Encrypt(tokens.AccessToken, command.ActorId),
            _encryption.Encrypt(tokens.RefreshToken, command.ActorId),
            command.Now.AddSeconds(tokens.ExpiresInSeconds),
            command.Now);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return plan;
    }
}
