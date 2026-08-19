// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Security;

// #3021 — the issuer and audience a FlowOS bearer token carries, and the ones it is validated against.
//
// These are constants with a fallback rather than a required setting, and that choice is the whole fix.
// The problem was that blank config switched ValidateIssuer/ValidateAudience OFF, so a token was accepted
// on signature and lifetime alone — from any issuer, for any audience. The obvious repair is to demand
// the settings and refuse to start without them. That repair is worse:
//
//   • compose passes `${Auth__Jwt__Issuer:-}` — an EMPTY string, not an absent variable — and `.env.example`
//     ships the key blank, so every operator who copies the template supplies an explicit "" that overrides
//     any default. Demanding the value turns a copied template into a refusal to start.
//   • and it buys nothing. An unset issuer does not need to be an error when a safe default exists: with
//     one, validation is ALWAYS on, both sides read the same value, and there is no half-configured state
//     to warn about.
//
// So blank means "use these", never "validate less". The issuing side (TelegramJwtService) and the
// validating side (SecurityExtensions) resolve through the same helper, which is what keeps them in step —
// two places deciding this independently is how they drift.
internal static class FlowJwtDefaults
{
    internal const string Issuer = "flowos";
    internal const string Audience = "flowos-api";

    internal static string IssuerOrDefault(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? Issuer : configured;

    internal static string AudienceOrDefault(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? Audience : configured;

    internal static JwtConfigResolution Resolve(string? issuer, string? audience) => new(
        IssuerOrDefault(issuer),
        AudienceOrDefault(audience),
        IssuerFromDefault: string.IsNullOrWhiteSpace(issuer),
        AudienceFromDefault: string.IsNullOrWhiteSpace(audience));
}

// Falling back is SAFE — validation stays on either way — but safe is not the same as visible, and this
// record exists to keep the two apart (raised by Tesseract reviewing #3021). A production host where
// someone forgot to set the issuer now rides the defaults and looks *identical* to one that was
// configured deliberately. That is the same shape this repo keeps getting caught by: a reassuring
// surface over a state nobody chose — the abandoned-deploy alert naming a cause that never happened, the
// merge gate reposting green over red, `status` printing "fresh" past its own TTL.
//
// The answer is not to refuse to start (that was the first attempt at #3021, and it would have been a
// self-inflicted outage). It is to say so out loud, once, where an operator looks.
internal sealed record JwtConfigResolution(
    string Issuer,
    string Audience,
    bool IssuerFromDefault,
    bool AudienceFromDefault)
{
    internal bool AnyFromDefault => IssuerFromDefault || AudienceFromDefault;
}
