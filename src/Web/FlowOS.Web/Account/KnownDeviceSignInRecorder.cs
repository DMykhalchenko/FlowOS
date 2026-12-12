// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.KnownDevices;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #12717 / DEC-337 item 5 — what the sign-in choke point asks after a session has been minted: which device is this, is it new, and what must the
// browser carry from now on.
public interface IKnownDeviceSignInRecorder
{
    Task RecordAsync(FlowOSUser user, CancellationToken cancellationToken);
}

internal sealed class KnownDeviceSignInRecorder(
    IHttpContextAccessor contextAccessor,
    IServiceScopeFactory scopeFactory,
    ILogger<KnownDeviceSignInRecorder> logger) : IKnownDeviceSignInRecorder
{
    public async Task RecordAsync(FlowOSUser user, CancellationToken cancellationToken)
    {
        if (contextAccessor.HttpContext is not { } http)
            return;

        // A refresh of a session that is already this person's (a changed password, a changed language) is not a sign-in: the device was recorded when it was.
        if (http.User.Identity?.IsAuthenticated == true && string.Equals(http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, user.Id.ToString(), StringComparison.OrdinalIgnoreCase))
            return;

        // It is a record, not a door: a sign-in is never refused, and never fails, because this could not be written.
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<RecordKnownDeviceSignInHandler>()
                .HandleAsync(
                    new RecordKnownDeviceSignInCommand(
                        PlatformActorId.From(user.Id),
                        http.Request.Cookies[KnownDeviceSignIn.CookieName],
                        KnownDeviceSignIn.LabelOf(http.Request.Headers.UserAgent.ToString()),
                        KnownDeviceSignIn.WayOf(http.Request.Path)),
                    cancellationToken)
                .ConfigureAwait(false);

            http.Response.Cookies.Append(
                KnownDeviceSignIn.CookieName,
                result.DeviceId,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = http.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Path = "/",
                    MaxAge = KnownDeviceSignIn.CookieLifetime,
                    IsEssential = true,
                });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The known-device record of a sign-in could not be written; the sign-in goes on.");
        }
    }
}
