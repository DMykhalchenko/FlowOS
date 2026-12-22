// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.Auth;

// The server side of a device's push token: PUT and DELETE /api/me/push-token through the pipeline that carries the person's tokens (ADR-0032).
public interface IShellPushTokens
{
    Task PutAsync(string provider, string token, CancellationToken cancellationToken);

    Task DeleteAsync(CancellationToken cancellationToken);
}
