// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Web.Telegram;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FlowOS.Tests.Component;

// #12209 — the ID token of «Log In With Telegram» is the only proof of who is signing in, so each way it can be wrong is refused: signature, issuer, audience, expiry, and a nonce that is
// missing or someone else's. The key is a local RSA pair standing in for Telegram's JWKS.
public sealed class TelegramOidcIdTokenTests
{
    private const string ClientId = "9040020545";
    private const string Nonce = "nonce-of-this-flow";
    private const long TelegramId = 8801216403L;
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "k1" };
    private static readonly RsaSecurityKey OtherKey = new(RSA.Create(2048)) { KeyId = "k1" };

    [Fact]
    public async Task AValidToken_AnswersTheTelegramId_NotSub()
    {
        var verified = await Validate(Token());

        Assert.Equal(TelegramId, verified?.TelegramUserId);
    }

    // #12539 — the `profile` scope's name names a new account, by the rule Google and Facebook use.
    [Fact]
    public async Task AValidToken_CarriesTheNameTelegramGave() =>
        Assert.Equal("Ірина Мороз", (await Validate(Token(name: "  Ірина Мороз ")))?.Name);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("someone@example.com")]
    public async Task ANameThatCannotNameAnAccount_IsNone_AndTheTokenStillSignsIn(string? name)
    {
        var verified = await Validate(Token(name: name));

        Assert.Equal(TelegramId, verified?.TelegramUserId);
        Assert.Null(verified?.Name);
    }

    [Fact]
    public async Task ANameLongerThanTheColumn_IsNone() =>
        Assert.Null((await Validate(Token(name: new string('я', FlowOS.BuildingBlocks.Domain.Platform.ProfileDisplayName.MaxLength + 1))))?.Name);

    [Fact]
    public async Task AWrongIssuer_IsRefused() =>
        Assert.Null(await Validate(Token(issuer: "https://evil.example")));

    [Fact]
    public async Task AWrongAudience_IsRefused() =>
        Assert.Null(await Validate(Token(audience: "123")));

    [Fact]
    public async Task AnExpiredToken_IsRefused() =>
        Assert.Null(await Validate(Token(issuedAt: Now.AddMinutes(-30), expires: Now.AddMinutes(-20))));

    [Fact]
    public async Task ATokenSignedByAnotherKey_IsRefused() =>
        Assert.Null(await Validate(Token(signWith: OtherKey)));

    [Fact]
    public async Task AMissingNonce_IsRefused() =>
        Assert.Null(await Validate(Token(nonce: null)));

    [Fact]
    public async Task AnotherFlowsNonce_IsRefused() =>
        Assert.Null(await Validate(Token(nonce: "someone-elses")));

    [Fact]
    public async Task ATokenWithoutANumericId_IsRefused() =>
        Assert.Null(await Validate(Token(includeId: false)));

    private static Task<TelegramOidcSignIn.TelegramIdToken?> Validate(string token) =>
        TelegramOidcSignIn.ValidateAsync(token, ClientId, [Key], Nonce, Now);

    private static string Token(
        string issuer = TelegramOidcSignIn.Issuer,
        string audience = ClientId,
        DateTimeOffset? issuedAt = null,
        DateTimeOffset? expires = null,
        SecurityKey? signWith = null,
        string? nonce = Nonce,
        bool includeId = true,
        string? name = "Test")
    {
        var claims = new Dictionary<string, object> { ["sub"] = "15015750865968788478" };
        if (name is not null)
            claims["name"] = name;
        if (includeId)
            claims["id"] = TelegramId;
        if (nonce is not null)
            claims["nonce"] = nonce;

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = (issuedAt ?? Now).UtcDateTime,
            NotBefore = (issuedAt ?? Now).UtcDateTime,
            Expires = (expires ?? Now.AddSeconds(30)).UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(signWith ?? Key, SecurityAlgorithms.RsaSha256),
        });
    }
}
