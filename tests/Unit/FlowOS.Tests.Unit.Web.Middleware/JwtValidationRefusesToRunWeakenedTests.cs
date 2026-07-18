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

    // #3021 follow-up (Tesseract, reviewing the fix) — falling back is SAFE, and safe is not the same as
    // VISIBLE. A host where someone forgot to set the issuer now rides the defaults and looks identical to
    // one configured on purpose. These pin the flags that let startup say so; the announcement itself is
    // JwtConfigurationAnnouncer, and without these flags it would have nothing to announce.
    [Fact]
    public void Resolve_RecordsThatABlankValueFellBackToTheDefault()
    {
        var resolution = FlowJwtDefaults.Resolve(issuer: null, audience: "");

        Assert.True(resolution.IssuerFromDefault);
        Assert.True(resolution.AudienceFromDefault);
        Assert.True(resolution.AnyFromDefault);
        Assert.Equal(FlowJwtDefaults.Issuer, resolution.Issuer);
        Assert.Equal(FlowJwtDefaults.Audience, resolution.Audience);
    }

    [Fact]
    public void Resolve_SaysNothingWhenBothWereConfigured()
    {
        var resolution = FlowJwtDefaults.Resolve("https://id.example", "some-audience");

        Assert.False(resolution.IssuerFromDefault);
        Assert.False(resolution.AudienceFromDefault);
        Assert.False(resolution.AnyFromDefault);
    }

    // A half-configured host is the one most worth telling: it is the shape where someone set one value,
    // believed they had set both, and nothing contradicted them.
    [Fact]
    public void Resolve_FlagsAHalfConfiguredHost()
    {
        var resolution = FlowJwtDefaults.Resolve("https://id.example", audience: null);

        Assert.False(resolution.IssuerFromDefault);
        Assert.True(resolution.AudienceFromDefault);
        Assert.True(resolution.AnyFromDefault);
    }
}
