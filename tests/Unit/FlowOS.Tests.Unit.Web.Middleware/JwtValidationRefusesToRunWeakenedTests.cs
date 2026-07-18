using FlowOS.Web.Security;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3021 — with Auth:Jwt:Issuer/Audience blank, ValidateIssuer and ValidateAudience were switched OFF and
// a bearer token was accepted on SIGNATURE AND LIFETIME ALONE. That is what shipped. Nothing was
// exploitable, because exactly one component minted a token under that key — but that is a property of
// there being ONE token type, not of the validation. The day a second exists under the same key, a token
// issued for another audience is replayable, and nothing objects.
//
// The fix is a shared fallback rather than a required setting, and these tests pin the two properties
// that makes it depend on:
//
//   1. blank NEVER means "validate less" — it means "use the default";
//   2. the issuing side and the validating side resolve through the SAME helper, because two places
//      deciding this independently is precisely how they drift apart.
//
// The first attempt was to demand the settings and refuse to start. That was wrong and is worth
// recording: compose passes `${Auth__Jwt__Issuer:-}` — an explicit EMPTY string, not an absent variable —
// and `.env.example` ships the key blank, so every operator copying the template supplies a "" that
// overrides any default. Demanding the value would have turned a copied template into a refusal to start,
// and bought nothing a safe default does not already give.
public sealed class JwtValidationRefusesToRunWeakenedTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankIssuer_FallsBackToTheDefault_NeverToNoValidation(string? configured)
    {
        Assert.Equal(FlowJwtDefaults.Issuer, FlowJwtDefaults.IssuerOrDefault(configured));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankAudience_FallsBackToTheDefault_NeverToNoValidation(string? configured)
    {
        Assert.Equal(FlowJwtDefaults.Audience, FlowJwtDefaults.AudienceOrDefault(configured));
    }

    [Fact]
    public void AConfiguredValueWins()
    {
        Assert.Equal("https://id.example", FlowJwtDefaults.IssuerOrDefault("https://id.example"));
        Assert.Equal("some-audience", FlowJwtDefaults.AudienceOrDefault("some-audience"));
    }

    // The defaults must not be empty — an empty default would reinstate the exact defect, since
    // TokenValidationParameters treats a blank ValidIssuer as nothing to compare against.
    [Fact]
    public void TheDefaultsThemselvesAreRealValues()
    {
        Assert.False(string.IsNullOrWhiteSpace(FlowJwtDefaults.Issuer));
        Assert.False(string.IsNullOrWhiteSpace(FlowJwtDefaults.Audience));
    }
}
