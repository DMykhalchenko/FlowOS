// SPDX-License-Identifier: Apache-2.0
using FlowOS.Media;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Settings;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace FlowOS.Web.FirstParty;

// The person's settings in the shell (#13890). The person is the token's; no route names one. A refused change is a 200 with its words: the field says them, and the value that stands comes with it.
internal static class FirstPartySettingsEndpoints
{
    // Wider than any IANA zone; the domain says whether it is one.
    private const int ZoneLength = 64;
    private const int TextLength = 500;

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/settings/profile", ReadProfileAsync).AllowAnonymous();
        app.MapPut("/api/me/settings/name", SaveNameAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/settings/city", SaveCityAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/settings/photo", SavePhotoAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/settings/photo", RemovePhotoAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/settings/notices", ReadNoticesAsync).AllowAnonymous();
        app.MapPost("/api/me/settings/notices/link", ConnectAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/settings/quiet-hours", SaveQuietHoursAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/settings/quiet-hours/pass-through", SavePassThroughAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadProfileAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await settings.GetProfileAsync(caller.ActorId, http.RequestAborted));
    }

    private static async Task<IResult> SaveNameAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ValueRequest>(http) is not { Value: { Length: <= TextLength } name })
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.SaveNameAsync(caller.ActorId, name, http.RequestAborted));
    }

    private static async Task<IResult> SaveCityAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ValueRequest>(http) is not { Value: { Length: <= TextLength } city })
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.SaveCityAsync(caller.ActorId, city, http.RequestAborted));
    }

    // The body is the photo itself. Its size and its kind are the upload policy's to judge, so what it refuses comes back in its words.
    private static async Task<IResult> SavePhotoAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, IOptions<MediaUploadPolicy> policy, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var kind = MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var type) ? type.MediaType.ToString() : string.Empty;
        var photo = await ReadUpToAsync(http.Request.Body, policy.Value.MaxSizeBytes + 1, http.RequestAborted);
        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.SavePhotoAsync(caller.ActorId, kind, photo, http.RequestAborted));
    }

    private static async Task<IResult> RemovePhotoAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.RemovePhotoAsync(caller.ActorId, http.RequestAborted));
    }

    // One byte past the limit is enough to know it was passed; the rest of a larger body is never held.
    private static async Task<byte[]> ReadUpToAsync(Stream body, long most, CancellationToken cancellationToken)
    {
        using var held = new MemoryStream();
        var part = new byte[81920];
        int read;
        while (held.Length < most && (read = await body.ReadAsync(part.AsMemory(0, (int)Math.Min(part.Length, most - held.Length)), cancellationToken)) > 0)
            held.Write(part, 0, read);
        return held.ToArray();
    }

    private static async Task<IResult> ReadNoticesAsync(
        string? zone, HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (!IsZone(zone))
            return InvalidRequest();

        return Answer(await settings.GetNoticesAsync(caller.ActorId, zone!, http.RequestAborted));
    }

    private static async Task<IResult> ConnectAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<LinkRequest>(http) is not { Channel: { } channel } asked || !Enum.IsDefined(channel))
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.ConnectAsync(caller.ActorId, channel, asked.SpaceId, http.RequestAborted));
    }

    private static async Task<IResult> SaveQuietHoursAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<QuietHoursRequest>(http) is not { IsEnabled: { } on, Start: { } start, End: { } end } asked || !IsZone(asked.Zone))
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.SaveQuietHoursAsync(caller.ActorId, on, start, end, asked.Zone!, http.RequestAborted));
    }

    private static async Task<IResult> SavePassThroughAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySettingsClient settings, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<PassThroughRequest>(http) is not { Kinds: { } kinds } asked || !IsZone(asked.Zone))
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await settings.SavePassThroughAsync(caller.ActorId, kinds, asked.Zone!, http.RequestAborted));
    }

    private static bool IsZone(string? zone) => zone is { Length: > 0 and <= ZoneLength } && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _);

    private static IResult Answer<T>(T value) => Results.Json(value, FirstPartyJson.Options);

    private static IResult InvalidRequest() => FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

    private sealed record ValueRequest(string? Value);

    private sealed record LinkRequest(NoticeChannelKind? Channel, Guid? SpaceId);

    private sealed record QuietHoursRequest(bool? IsEnabled, TimeOnly? Start, TimeOnly? End, string? Zone);

    private sealed record PassThroughRequest(QuietHoursPassThrough? Kinds, string? Zone);
}
