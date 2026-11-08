// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Localization;

// D52-K12 (owner 07.11): «Звук натискань» is ON for everyone and is kept in the ACCOUNT, so it follows the person across devices — as the language does, as a user claim (CultureEndpoints). Only the
// exception is stored: the claim exists to say «off», and no claim means on, so an account that never touched the setting carries nothing.
internal static class UiPreferenceClaims
{
    public const string PressSound = "flowos:ui:press-sound";

    public const string Off = "off";

    public static bool PressSoundIsOff(ClaimsPrincipal user) => user.HasClaim(PressSound, Off);
}

internal static class UiPreferenceEndpoints
{
    public static WebApplication MapUiPreferenceEndpoints(this WebApplication app)
    {
        // A same-site POST from press-sound.js with the auth cookie (SameSite=Lax): the same shape as /culture/set, which also carries no antiforgery token.
        app.MapPost("/ui/press-sound", SetPressSoundAsync)
           .RequireAuthorization()
           .DisableAntiforgery();
        return app;
    }

    private static async Task<IResult> SetPressSoundAsync(
        HttpContext context,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        [FromForm] bool enabled)
    {
        var user = await userManager.GetUserAsync(context.User);
        if (user is null)
            return Results.Unauthorized();

        var existing = (await userManager.GetClaimsAsync(user)).Where(c => c.Type == UiPreferenceClaims.PressSound).ToList();
        if (enabled && existing.Count > 0)
            await userManager.RemoveClaimsAsync(user, existing);
        else if (!enabled && existing.Count == 0)
            await userManager.AddClaimAsync(user, new Claim(UiPreferenceClaims.PressSound, UiPreferenceClaims.Off));

        // The claim rides the sign-in cookie: rebuild it so the next request already reads the new value.
        await signInManager.RefreshSignInAsync(user);
        return Results.NoContent();
    }
}
