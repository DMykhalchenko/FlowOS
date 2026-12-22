// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Headers;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.Booking;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Security;

namespace FlowOS.Web.FirstParty;

// ADR-0032 §6 / #11867: what the native shell asks of the host as the signed-in person. Every route is anonymous to the cookie pipeline and takes its person
// from the bearer token alone (fos_ft_…); no route reads a person from its path, query or body.
public static class FirstPartyApiEndpoints
{
    private const int RetryAfterSeconds = 60;

    public static WebApplication MapFirstPartyApiEndpoints(this WebApplication app)
    {
        app.MapGet("/api/me", ReadMeAsync).AllowAnonymous();
        app.MapGet("/api/me/devices", ListDevicesAsync).AllowAnonymous();
        app.MapDelete("/api/me/devices/{id:guid}", EndDeviceAsync).AllowAnonymous();
        app.MapGet("/api/me/bookings", ListBookingsAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> ReadMeAsync(HttpContext http, ResolveFirstPartyCallerHandler callers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(new Dictionary<string, object> { ["actor_id"] = caller.ActorId.Value, ["device_id"] = caller.SessionId });
    }

    private static async Task<IResult> ListDevicesAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, MyDevicesHandler devices, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var list = await devices.ListAsync(caller, http.RequestAborted);
        return Results.Json(list.Select(d => new Dictionary<string, object>
        {
            ["id"] = d.Id,
            ["label"] = d.Label,
            ["granted_at"] = d.GrantedAt,
            ["last_used_at"] = d.LastUsedAt,
            ["this_device"] = d.IsThisDevice,
        }));
    }

    private static async Task<IResult> EndDeviceAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, MyDevicesHandler devices, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await devices.EndAsync(caller, id, http.RequestAborted) ? Results.NoContent() : Refused("not_found", StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ListBookingsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentBookingClient bookings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var upcoming = await bookings.GetUpcomingBookingsAsync(caller.ActorId, http.RequestAborted);
        return Results.Json(upcoming.Select(b => new Dictionary<string, object?>
        {
            ["booking_id"] = b.BookingId,
            ["slot_id"] = b.SlotId,
            ["studio"] = b.TenantName,
            ["title"] = b.SlotTitle,
            ["start_utc"] = b.StartUtc,
            ["end_utc"] = b.EndUtc,
            ["status"] = b.Status,
            ["instructor"] = b.InstructorDisplayName,
            ["class_cancelled"] = b.SlotCancelled,
        }));
    }

    // An unknown token is throttled by address before the database is read again, a known one by its person.
    private static async Task<(FirstPartyCaller? Caller, IResult? Refusal)> AuthorizeAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var address = SecurityExtensions.ResolveClientIp(http);
        if (!ipLimits.TakeForAddress(address, 0))
            return (null, TooMany(http));

        http.Response.Headers.CacheControl = "no-store";
        var caller = AuthenticationHeaderValue.TryParse(http.Request.Headers.Authorization, out var header)
            && string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) && header.Parameter is { Length: > 0 } token
                ? await callers.HandleAsync(token, http.RequestAborted)
                : null;
        if (caller is null)
        {
            ipLimits.TakeForAddress(address, 1);
            http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return (null, Refused("invalid_token", StatusCodes.Status401Unauthorized));
        }

        return limits.TakeForPerson(caller.ActorId) ? (caller, null) : (null, TooMany(http));
    }

    private static IResult TooMany(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Refused("rate_limited", StatusCodes.Status429TooManyRequests);
    }

    private static IResult Refused(string error, int status) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: status);
}
