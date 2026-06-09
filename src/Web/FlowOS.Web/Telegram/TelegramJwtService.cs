using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.MiniApp;
using Microsoft.IdentityModel.Tokens;

namespace FlowOS.Web.Telegram;

internal sealed class TelegramJwtService : IJwtTokenService
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    private readonly IConfiguration _configuration;

    public TelegramJwtService(IConfiguration configuration) => _configuration = configuration;

    public string IssueMiniAppToken(TenantId tenantId, long telegramUserId, string? firstName, string? languageCode)
    {
        var jwtSection = _configuration.GetSection("Auth:Jwt");
        var signingKey = jwtSection["SigningKey"]
            ?? throw new InvalidOperationException("Auth:Jwt:SigningKey is not configured.");
        var issuer = jwtSection["Issuer"];
        var audience = jwtSection["Audience"];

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
