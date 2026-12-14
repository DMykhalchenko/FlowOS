// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Headers;
using System.Text;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Security;

namespace FlowOS.Web.DeveloperPlatform;

// The door a third-party app uses (ADR-0028). It carries no cookie and no FlowOS session: the token is the whole identity.
public static class PublicApiEndpoints
{
    private const int RetryAfterSeconds = 60;

    private static readonly Dictionary<AppScope, string> ScopeNames = new()
    {
        [AppScope.SchedulingRead] = "Scheduling.Read",
        [AppScope.BookingRead] = "Booking.Read",
        [AppScope.MembershipRead] = "Membership.Read",
        [AppScope.AttendanceRead] = "Attendance.Read",
        [AppScope.ClientReadBasic] = "Client.ReadBasic",
        [AppScope.ClientReadFull] = "Client.ReadFull",
        [AppScope.ShopRead] = "Shop.Read",
        [AppScope.LeasingRead] = "Leasing.Read",
    };

    public static string NameOf(AppScope scope) => ScopeNames[scope];

    public static AppScope? ScopeOf(string name) =>
        ScopeNames.Where(pair => pair.Value == name).Select(pair => (AppScope?)pair.Key).FirstOrDefault();

    public static WebApplication MapPublicApiEndpoints(this WebApplication app)
    {
        app.MapPost("/api/oauth/token", IssueTokenAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/v1/installation", ReadInstallationAsync).AllowAnonymous();
        app.MapGet("/api/v1/classes", ReadClassesAsync).AllowAnonymous();
        app.MapGet("/api/v1/classes/{classId:guid}/bookings", ReadBookingsAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> IssueTokenAsync(HttpContext http, IssueApiTokensHandler tokens, PublicApiLimits limits)
    {
        if (!limits.TakeForAddress(SecurityExtensions.ResolveClientIp(http), 1))
            return TooMany(http);
        http.Response.Headers.CacheControl = "no-store";
        if (!http.Request.HasFormContentType)
            return Refused("invalid_request", StatusCodes.Status400BadRequest);

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        var (clientId, secret) = ReadClient(http, form);
        if (!Guid.TryParse(clientId, out var id) || secret.Length == 0)
            return Refused("invalid_client", StatusCodes.Status401Unauthorized);

        ApiTokenOutcome outcome;
        switch (form["grant_type"].ToString())
        {
            case "authorization_code":
                outcome = await tokens.ExchangeCodeAsync(
                    id, secret, form["code"].ToString(), form["redirect_uri"].ToString(), form["code_verifier"].ToString(), http.RequestAborted);
                break;
            case "refresh_token":
                outcome = await tokens.RefreshAsync(id, secret, form["refresh_token"].ToString(), http.RequestAborted);
                break;
            default:
                return Refused("unsupported_grant_type", StatusCodes.Status400BadRequest);
        }

        if (outcome.Pair is not { } pair)
        {
            return outcome.ClientRefused
                ? Refused("invalid_client", StatusCodes.Status401Unauthorized)
                : Refused("invalid_grant", StatusCodes.Status400BadRequest);
        }

        return Results.Json(new Dictionary<string, object>
        {
            ["access_token"] = pair.AccessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)ApiToken.AccessLifetime.TotalSeconds,
            ["refresh_token"] = pair.RefreshToken,
            ["scope"] = string.Join(' ', pair.Scopes.Select(NameOf)),
        });
    }

    private static async Task<IResult> ReadInstallationAsync(HttpContext http, ResolveApiCallerHandler callers, PublicApiLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, limits);
        if (caller is null)
            return refusal!;

        return Results.Json(new Dictionary<string, object>
        {
            ["installation_id"] = caller.InstallationId.Value,
            ["studio_id"] = caller.TenantId.Value,
            ["scopes"] = caller.Scopes.Select(NameOf).ToArray(),
        });
    }

    private static async Task<IResult> ReadClassesAsync(
        HttpContext http, string? from, string? to, ResolveApiCallerHandler callers, PublicApiLimits limits,
        IScheduleSlotRepository slots, IHallRepository halls, IStudioInstructorRepository instructors)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, limits, AppScope.SchedulingRead);
        return caller is null
            ? refusal!
            : await PublicApiReads.ClassesAsync(caller.TenantId, from, to, slots, halls, instructors, http.RequestAborted);
    }

    private static async Task<IResult> ReadBookingsAsync(
        HttpContext http, Guid classId, ResolveApiCallerHandler callers, PublicApiLimits limits,
        IScheduleSlotRepository slots, IBookingRepository bookings)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, limits, AppScope.BookingRead);
        return caller is null
            ? refusal!
            : await PublicApiReads.BookingsAsync(caller.TenantId, classId, slots, bookings, http.RequestAborted);
    }

    // Every API route goes through here: an unknown token is throttled by address before the database is read again,
    // a known one by its (studio, app) pair.
    private static async Task<(ApiCaller? Caller, IResult? Refusal)> AuthorizeAsync(
        HttpContext http, ResolveApiCallerHandler callers, PublicApiLimits limits, AppScope? required = null)
    {
        var address = SecurityExtensions.ResolveClientIp(http);
        if (!limits.TakeForAddress(address, 0))
            return (null, TooMany(http));

        var caller = AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var header)
            && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) && header.Parameter is { Length: > 0 } token
                ? await callers.HandleAsync(token, http.RequestAborted)
                : null;
        if (caller is null)
        {
            limits.TakeForAddress(address, 1);
            http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return (null, Refused("invalid_token", StatusCodes.Status401Unauthorized));
        }

        if (!limits.TakeForPair(caller.TenantId.Value, caller.AppId.Value))
            return (null, TooMany(http));
        if (required is { } scope && !caller.Scopes.Contains(scope))
        {
            http.Response.Headers.WWWAuthenticate = $"Bearer error=\"insufficient_scope\", scope=\"{NameOf(scope)}\"";
            return (null, Refused("insufficient_scope", StatusCodes.Status403Forbidden));
        }

        return (caller, null);
    }

    // RFC 6749 §2.3.1: the secret may come in the Basic header or in the form.
    private static (string ClientId, string Secret) ReadClient(HttpContext http, IFormCollection form)
    {
        if (AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var header)
            && string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase) && header.Parameter is { } encoded)
        {
            var buffer = new byte[encoded.Length];
            if (Convert.TryFromBase64String(encoded, buffer, out var length))
            {
                var parts = Encoding.UTF8.GetString(buffer, 0, length).Split(':', 2);
                if (parts.Length == 2)
                    return (Uri.UnescapeDataString(parts[0]), Uri.UnescapeDataString(parts[1]));
            }
        }

        return (form["client_id"].ToString(), form["client_secret"].ToString());
    }

    private static IResult TooMany(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Refused("rate_limited", StatusCodes.Status429TooManyRequests);
    }

    private static IResult Refused(string error, int status) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: status);
}
