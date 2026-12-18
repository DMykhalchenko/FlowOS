// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Telegram;

public static class TelegramOidcCallbackEndpoint
{
    public static WebApplication MapTelegramOidcCallback(this WebApplication app)
    {
        app.MapGet(FlowOS.Web.Telegram.TelegramOidcSignIn.CallbackPath, (
                HttpContext ctx,
                FlowOS.Web.Telegram.TelegramOidcSignIn oidc,
                IHttpClientFactory http,
                FlowOS.Web.Telegram.ITelegramKeyAccounts keyAccounts,
                FlowOS.Modules.Telegram.Application.Ports.IPlatformTelegramBindingRepository bindings,
                FlowOS.Web.Telegram.ITelegramSignInRegistration registration,
                Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser> userManager,
                Microsoft.AspNetCore.Identity.SignInManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser> signInManager,
                FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate releaseFlags,
                ILogger<FlowOS.Web.Telegram.TelegramOidcSignIn> logger,
                CancellationToken ct) =>
            oidc.CallbackAsync(ctx, http, keyAccounts, bindings, registration, userManager, signInManager, releaseFlags, logger, ct)).AllowAnonymous(); // #12209
        return app;
    }
}
