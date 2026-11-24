// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Localization;

// D52-K12 (owner 07.11), D52-X32 (24.11): «Звук натискань» and «Звук сповіщень» are ON for everyone and is kept in the ACCOUNT, so it follows the person across devices — as the language does, as a user claim (CultureEndpoints). Only the
// exception is stored: the claim exists to say «off», and no claim means on, so an account that never touched the setting carries nothing.
internal static class UiPreferenceClaims
{
    public const string PressSound = "flowos:ui:press-sound";

    public const string NotifySound = "flowos:ui:notify-sound";

    public const string Off = "off";

    public static bool PressSoundIsOff(ClaimsPrincipal user) => user.HasClaim(PressSound, Off);

    public static bool NotifySoundIsOff(ClaimsPrincipal user) => user.HasClaim(NotifySound, Off);
}

internal static class UiPreferenceEndpoints
{
    public static WebApplication MapUiPreferenceEndpoints(this WebApplication app)
    {
        // A same-site POST from press-sound.js with the auth cookie (SameSite=Lax): the same shape as /culture/set, which also carries no antiforgery token.
        app.MapPost("/ui/press-sound", SetPressSoundAsync)
           .RequireAuthorization()
           .DisableAntiforgery();
        app.MapPost("/ui/notify-sound", SetNotifySoundAsync)
           .RequireAuthorization()
           .DisableAntiforgery();
        return app;
    }

    private static Task<IResult> SetPressSoundAsync(
        HttpContext context, UserManager<FlowOSUser> userManager, SignInManager<FlowOSUser> signInManager, [FromForm] bool enabled) =>
        SetAsync(UiPreferenceClaims.PressSound, context, userManager, signInManager, enabled);

    private static Task<IResult> SetNotifySoundAsync(
        HttpContext context, UserManager<FlowOSUser> userManager, SignInManager<FlowOSUser> signInManager, [FromForm] bool enabled) =>
        SetAsync(UiPreferenceClaims.NotifySound, context, userManager, signInManager, enabled);

    private static async Task<IResult> SetAsync(
        string claimType, HttpContext context, UserManager<FlowOSUser> userManager, SignInManager<FlowOSUser> signInManager, bool enabled)
    {
        var user = await userManager.GetUserAsync(context.User);
        if (user is null)
            return Results.Unauthorized();

        var existing = (await userManager.GetClaimsAsync(user)).Where(c => c.Type == claimType).ToList();
        if (enabled && existing.Count > 0)
            await userManager.RemoveClaimsAsync(user, existing);
        else if (!enabled && existing.Count == 0)
            await userManager.AddClaimAsync(user, new Claim(claimType, UiPreferenceClaims.Off));

        // The claim rides the sign-in cookie: rebuild it so the next request already reads the new value.
        await signInManager.RefreshSignInAsync(user);
        return Results.NoContent();
    }
}
