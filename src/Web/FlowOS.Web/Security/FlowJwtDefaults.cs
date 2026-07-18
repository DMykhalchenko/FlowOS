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
}
