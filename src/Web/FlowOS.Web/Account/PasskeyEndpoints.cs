// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Text;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// #5325 — passkey / Face ID as a RESERVE AUTHENTICATOR (DEC-116 (ruling 3 is DEC-117's)): a way into an account that already
/// exists, never a way to mint the account key.
/// </summary>
/// <remarks>
/// <para>The invariant is structural here rather than checked. <see cref="SignInManager{TUser}.PasskeySignInAsync"/>
/// resolves a user by the credential id the authenticator returns — there is no branch in which it can
/// arrive at "no such user" and create one, and no phone number passes through this file at all. That is
/// why passkey does not weaken DEC-116/DEC-121: the number is still the only thing that mints the key,
/// and a passkey can only ever be attached to an account that a proven number already created.
/// <c>PasskeyNeverRegistersAnAccountTests</c> holds that shape rather than trusting this paragraph.</para>
///
/// <para><b>Registration requires an authenticated session, and the sheet on the door cannot offer it.</b>
/// Registering a passkey says "this authenticator speaks for THIS account"; an anonymous surface has no
/// account to point at, so a passkey registered there could only be attached to an account claimed by
/// whoever is standing at the door. The door therefore offers passkey as a way IN
/// (<c>/account/passkey/request-options</c> + <c>/account/passkey/assert</c>, both anonymous), and
/// registration lives behind an authenticated session in Безпека settings.</para>
///
/// <para><b>The state is not in these payloads.</b> Both ceremonies are two round-trips, and the
/// challenge that binds them is held by <see cref="SignInManager{TUser}"/> in its own cookie rather than
/// echoed to the browser — so nothing here carries a challenge in a form a caller could choose.</para>
/// </remarks>
internal static class PasskeyEndpoints
{
    public static WebApplication MapPasskeyEndpoints(this WebApplication app)
    {
        // UNMETERED, and that is not an oversight. Conditional mediation fires this on EVERY paint of
        // the sign-in door, before the person has done anything — so metering it on a sign-in counter
        // spends someone's budget for opening a page. Measured live during #5325: on `account-login` the
        // door's own automatic request exhausted the window and then 429'd the passkey path for every
        // visitor from that source. It names no credential and answers nothing about any account
        // (`HandleRequestOptions`), so there is nothing here to ration.
        app.MapPost("/account/passkey/request-options", HandleRequestOptions)
           .AllowAnonymous()
           .DisableAntiforgery();

        // The ATTEMPT is metered, on its own counter rather than the login one — #5139's rule that one
        // counter must not serve two jobs. A passkey attempt needs a credential id an attacker does not
        // have, so it is a weaker enumeration lever than a password guess and wants its own ceiling;
        // sharing `account-login` would also let passkey traffic lock a person out of typing a password.
        app.MapPost("/account/passkey/assert", HandleAssert)
           .AllowAnonymous()
           .RequireRateLimiting("passkey-assert")
           .DisableAntiforgery();

        app.MapPost("/account/passkey/creation-options", HandleCreationOptions)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/passkey/register", HandleRegister)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/passkey/remove", HandleRemove)
           .RequireAuthorization()
           .DisableAntiforgery();

        return app;
    }

    /// <summary>Assertion options for a DISCOVERABLE credential — no user, and deliberately so.</summary>
    /// <remarks>
    /// Passing a user here would produce an `allowCredentials` list, which is an account-existence oracle
    /// for anyone who can name an identifier — the same enumeration class the phone door is built to
    /// avoid (#5249, <c>HandlePhoneDoorSend</c>). A null user asks the authenticator "do you hold anything
    /// for this site", which only the device can answer and which reveals nothing to the caller.
    /// </remarks>
    private static async Task<IResult> HandleRequestOptions(SignInManager<FlowOSUser> signInManager)
    {
        var optionsJson = await signInManager.MakePasskeyRequestOptionsAsync(user: null);
        return Results.Content(optionsJson, "application/json");
    }

    private static async Task<IResult> HandleAssert(
        SignInManager<FlowOSUser> signInManager,
        PasskeyCredentialRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CredentialJson))
            return Results.BadRequest();

        SignInResult result;
        try
        {
            result = await signInManager.PasskeySignInAsync(request.CredentialJson);
        }
        catch (InvalidOperationException)
        {
            // NO CEREMONY IS UNDERWAY — the challenge cookie `MakePasskeyRequestOptionsAsync` sets is
            // absent or expired, and Identity THROWS for that rather than returning a failed sign-in.
            // Reachable without any attacker: a tab left open past the five-minute authenticator timeout,
            // or a second submit after the first consumed the state. Unhandled it is a 500, which is both
            // a worse answer than "no" and a distinguishable one — the uniform refusal below is the
            // anti-enumeration guarantee this endpoint shares with the phone door (#5249).
            result = SignInResult.Failed;
        }

        if (!result.Succeeded)
        {
            // One answer for every failure, like the phone door: "this credential is unknown here" and
            // "this account is locked out" are two facts a caller must not be able to tell apart.
            return Results.Json(new PasskeyAssertResponse(false, null));
        }

        return Results.Json(new PasskeyAssertResponse(true, AccountEndpoints.SanitizeReturnUrl(request.ReturnUrl)));
    }

    private static async Task<IResult> HandleCreationOptions(
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IAccountIdentityReader identities,
        Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource> shared,
        ClaimsPrincipal principal)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        // This string is what the OS credential picker shows beside «FlowOS», so it has to be the thing the person recognises as WHICH
        // account this is. It used to be the key (`UserName`), which since DEC-432 may be `tg-<id>`; #12190 — a confirmed phone, then a
        // confirmed address, then the profile's name, then «Без імені» (an account may have no name yet: the name gate runs after the door, #5205).
        var identity = await identities.ReadAsync(PlatformActorId.From(user.Id), CancellationToken.None);
        var label = identity?.LabelOr(shared["Account.Unnamed"]) ?? shared["Account.Unnamed"];
        var userEntity = new PasskeyUserEntity
        {
            Id = await userManager.GetUserIdAsync(user),
            Name = label,
            DisplayName = label,
        };

        var optionsJson = await signInManager.MakePasskeyCreationOptionsAsync(userEntity);
        return Results.Content(optionsJson, "application/json");
    }

    private static async Task<IResult> HandleRegister(
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        ClaimsPrincipal principal,
        PasskeyCredentialRequest request)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        if (string.IsNullOrWhiteSpace(request.CredentialJson))
            return Results.BadRequest();

        var attestation = await signInManager.PerformPasskeyAttestationAsync(request.CredentialJson);
        if (!attestation.Succeeded)
            return Results.Json(new PasskeyRegisterResponse(false));

        // The attestation carries the user entity the CEREMONY was started for. Attaching its passkey to
        // whoever happens to be signed in now would let a ceremony begun in one session land on another
        // account, so the two identities must be the same one.
        if (!string.Equals(attestation.UserEntity.Id, await userManager.GetUserIdAsync(user), StringComparison.Ordinal))
            return Results.Json(new PasskeyRegisterResponse(false));

        var passkey = attestation.Passkey;
        passkey.Name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim();

        var identityResult = await userManager.AddOrUpdatePasskeyAsync(user, passkey);
        return Results.Json(new PasskeyRegisterResponse(identityResult.Succeeded));
    }

    private static async Task<IResult> HandleRemove(
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        ClaimsPrincipal principal,
        [Microsoft.AspNetCore.Mvc.FromForm] PasskeyRemoveRequest request)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
            return Results.Unauthorized();

        if (string.IsNullOrWhiteSpace(request.CredentialId))
            return Results.Redirect("/me/settings?category=security");

        byte[] credentialId;
        try
        {
            credentialId = Base64Url.DecodeFromChars(request.CredentialId);
        }
        catch (FormatException)
        {
            return Results.Redirect("/me/settings?category=security");
        }

        // A passkey is a RESERVE authenticator: with the number (the account key) or any other way in beside it, even the last
        // key goes, so a lost device stays revokable. Only when the key is the ONLY way the account has is it refused (DEC-295 item 1).
        var ways = await SignInWaysReader.ReadAsync(userManager, user, telegramBindings, CancellationToken.None);
        if (!ways.CanRemove(SignInWay.Passkey))
            return Results.Redirect("/account/settings/security?error=last_credential");

        await userManager.RemovePasskeyAsync(user, credentialId);
        return Results.Redirect("/me/settings?category=security");
    }

    internal sealed record PasskeyCredentialRequest(string? CredentialJson, string? Name, string? ReturnUrl);

    internal sealed record PasskeyAssertResponse(bool Succeeded, string? ReturnUrl);

    internal sealed record PasskeyRegisterResponse(bool Succeeded);

    internal sealed class PasskeyRemoveRequest
    {
        public string? CredentialId { get; set; }
    }
}
