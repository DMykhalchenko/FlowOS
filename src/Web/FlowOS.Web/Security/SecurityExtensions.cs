using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace FlowOS.Web.Security;

internal static class SecurityExtensions
{
    internal static IServiceCollection AddFlowOsSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddFlowOsAuthentication(configuration);
        services.AddFlowOsRateLimiting(configuration);
        services.AddFlowOsCors(configuration);
        return services;
    }

    private static IServiceCollection AddFlowOsAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection("Auth:Jwt");
        var issuer = jwtSection["Issuer"];
        var audience = jwtSection["Audience"];
        var signingKey = jwtSection["SigningKey"];

        if (string.IsNullOrWhiteSpace(signingKey))
            return services;

        // #3021 — a token used to be accepted on SIGNATURE AND LIFETIME ALONE whenever these two were
        // blank, which is exactly what shipped: ValidateIssuer/ValidateAudience were switched off by the
        // absence of a value. Nothing was exploitable, because only one component ever minted a token
        // under this key — but that is a property of there being ONE token type, not of the validation.
        // The day a second one exists under the same key, a token issued for another audience becomes
        // replayable here, and nothing would object.
        //
        // Blank now means "use the default" (FlowJwtDefaults), never "validate less". Validation below is
        // therefore unconditional. Demanding the settings instead was the first attempt and was wrong:
        // compose passes `${Auth__Jwt__Issuer:-}` — an explicit empty string — so it would have turned a
        // copied .env template into a refusal to start, and bought nothing a safe default doesn't give.
        // Safe is not the same as visible: a host that fell back looks identical to one configured on
        // purpose, so the resolution is carried forward and announced once at startup
        // (JwtConfigurationAnnouncer). Raised by Tesseract reviewing #3021 — the fix closed a hole in the
        // validation and opened a quiet one next to it.
        var resolution = FlowJwtDefaults.Resolve(issuer, audience);
        services.AddSingleton(resolution);
        services.AddHostedService<JwtConfigurationAnnouncer>();

        // JWT is added as an additional scheme for API endpoints only.
        // Identity cookie auth (registered by AddPlatformInfrastructure) remains the default
        // scheme so that unauthenticated Blazor page requests redirect to /account/sign-in
        // instead of receiving a 403 JWT challenge response.
        services
            .AddAuthentication()
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = resolution.Issuer,
                    ValidateAudience = true,
                    ValidAudience = resolution.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
                };
            });

        return services;
    }

    private static IServiceCollection AddFlowOsRateLimiting(
        this IServiceCollection services, IConfiguration configuration)
    {
        // #2886 — the public conversion-lead form gets its OWN, much tighter per-IP cap than the general
        // "anonymous" browsing limit: a genuine practitioner submits ONE lead (a retry or two after a field
        // error at most), so a low ceiling is invisible to them but stops a bot flooding UNIQUE (email, city)
        // rows past the (email, lower(city)) dedupe index. Config-driven + toggleable (RateLimiting:Conversion:*).
        var conversionSection = configuration.GetSection("RateLimiting:Conversion");
        var conversionEnabled = conversionSection.GetValue("Enabled", true);
        var conversionPermitLimit = conversionSection.GetValue("PermitLimit", 5);
        var conversionWindowMinutes = conversionSection.GetValue("WindowMinutes", 10);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Anonymous endpoints: 60 requests per minute per IP
            options.AddPolicy("anonymous", context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // Authenticated endpoints: 300 requests per minute per tenant
            options.AddPolicy("authenticated", context =>
            {
                var tenantId = context.User.FindFirst("tenant_id")?.Value
                    ?? context.User.FindFirst("tenantId")?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown";

                return RateLimitPartition.GetFixedWindowLimiter(tenantId, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 300,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #2886 — the conversion-lead endpoint: a tight per-IP cap (default 5 / 10 min), far below the
            // 60/min anonymous browsing limit. Toggle off with RateLimiting:Conversion:Enabled=false, which
            // makes the policy a pass-through (no limiter) so the endpoint stays reachable with the control
            // disabled. The 429 short-circuits BEFORE the handler, so a throttled burst persists no leads.
            options.AddPolicy("conversion", context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                if (!conversionEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = conversionPermitLimit,
                    Window = TimeSpan.FromMinutes(conversionWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });
        });

        return services;
    }

    private static IServiceCollection AddFlowOsCors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var allowedOrigins = configuration
            .GetSection("Security:AllowedOrigins")
            .Get<string[]>() ?? [];

        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                if (allowedOrigins.Length > 0)
                    policy.WithOrigins(allowedOrigins);
                else
                    policy.WithOrigins("https://localhost");

                policy
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("X-Correlation-Id");
            });
        });

        return services;
    }
}
