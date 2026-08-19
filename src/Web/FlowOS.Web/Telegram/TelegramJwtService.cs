// SPDX-License-Identifier: Apache-2.0
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using Microsoft.IdentityModel.Tokens;

namespace FlowOS.Web.Telegram;

internal sealed class TelegramJwtService : IJwtTokenService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    private readonly IConfiguration _configuration;

    public TelegramJwtService(IConfiguration configuration) => _configuration = configuration;

    public string IssueMiniAppToken(
        TenantId tenantId,
        long telegramUserId,
        string? firstName,
        string? languageCode,
        PlatformActorId? actorId)
    {
        var jwtSection = _configuration.GetSection("Auth:Jwt");

        // #2971 — an EMPTY key is "not configured", not "a key that happens to be empty". appsettings.json
        // ships `"SigningKey": ""`, and SecurityExtensions already reads that as unset (IsNullOrWhiteSpace)
        // and skips registering the bearer scheme. This guard checked only for null, so the empty default
        // sailed past it and died several layers down inside SymmetricSecurityKey with
        // «IDX10703: key length is zero» — a 500 naming a class the reader never wrote, instead of the
        // setting they forgot. Found by the first real end-to-end call this endpoint has ever had: it had
        // no caller until now, so nobody had reached the line.
        var signingKey = jwtSection["SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey))
            throw new InvalidOperationException("Auth:Jwt:SigningKey is not configured.");

        // #3021 — issuing and validating are ONE decision, so both sides resolve through the same helper.
        // The validator now always checks iss/aud, and a token minted without them would be a perfectly
        // signed credential that every endpoint rejects: a break that reads as an auth bug and is really a
        // config one. Sharing the fallback is what stops the two sides drifting apart.
        var issuer = FlowJwtDefaults.IssuerOrDefault(jwtSection["Issuer"]);
        var audience = FlowJwtDefaults.AudienceOrDefault(jwtSection["Audience"]);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, telegramUserId.ToString()),
            new("tenant_id", tenantId.Value.ToString()),
            new("telegram_user_id", telegramUserId.ToString()),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
        };

        // #3016 — the bound actor, and ONLY when the binding is active. An unlinked session still gets a
        // token (the Mini App needs one to learn it is unlinked), and that token must not carry an
        // identity it has not earned: absence of this claim is what makes it unable to read anything.
        if (actorId is { } actor)
            claims.Add(new Claim(FlowClaimTypes.PlatformActorId, actor.Value.ToString()));

        if (!string.IsNullOrWhiteSpace(firstName))
            claims.Add(new Claim("given_name", firstName));

        if (!string.IsNullOrWhiteSpace(languageCode))
            claims.Add(new Claim("locale", languageCode));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: now,
            expires: now.Add(TokenLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
