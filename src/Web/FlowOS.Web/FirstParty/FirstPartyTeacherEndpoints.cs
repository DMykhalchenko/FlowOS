// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.People;

namespace FlowOS.Web.FirstParty;

// «Викладачі» of the shell (#13923). The person is the token's: what is read of a teacher is what this person has with them, and what is changed is this person's own side of it.
internal static class FirstPartyTeacherEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/teachers", ReadAsync).AllowAnonymous();
        app.MapGet("/api/me/teachers/nearby", ReadNearbyAsync).AllowAnonymous();
        app.MapGet("/api/me/teachers/{id:guid}", ReadCardAsync).AllowAnonymous();
        app.MapDelete("/api/me/teachers/{id:guid}", RemoveAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/teachers/{id:guid}/contacts/{channel}", ShareAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/teachers/{id:guid}/favorite", FavoriteAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/teachers/{id:guid}/schedule", ReadTeacherScheduleAsync).AllowAnonymous();
        app.MapGet("/api/me/teachers/spaces/{id:guid}/schedule", ReadSpaceScheduleAsync).AllowAnonymous();
    }

    // The app has no configuration of its own, so whether the page is released comes with it.
    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, IReleaseFlagGate released, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        var read = await page.ReadAsync(caller.ActorId, http.RequestAborted);
        return Results.Json(read with { SettingsOnly = !released.IsEnabled(ReleaseFlags.RelationshipsTeachersPage) }, FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadNearbyAsync(
        bool? everywhere, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await page.ReadNearbyAsync(caller.ActorId, everywhere ?? false, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadCardAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersClient teachers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await teachers.GetCardAsync(caller.ActorId, new PlatformActorId(id), http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> RemoveAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersClient teachers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await AnswerAsync(async () =>
        {
            await teachers.RemoveAsync(caller.ActorId, new PlatformActorId(id), http.RequestAborted);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> ShareAsync(
        Guid id, string channel, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersClient teachers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (ChannelOf(channel) is not { } contact)
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);
        if (await FirstPartyApiEndpoints.BodyAsync<ShareRequest>(http) is not { } request)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await AnswerAsync(async () =>
        {
            await teachers.SetDisclosureAsync(caller.ActorId, new PlatformActorId(id), contact, request.Show, http.RequestAborted);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> FavoriteAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<FavoriteRequest>(http) is not { Favorite: { } favorite })
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await AnswerAsync(async () => Results.Json(await page.SetFavoriteAsync(caller.ActorId, new PlatformActorId(id), favorite, http.RequestAborted), FirstPartyJson.Options));
    }

    private static Task<IResult> ReadTeacherScheduleAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadScheduleAsync(id, false, http, callers, page, ipLimits, limits);

    private static Task<IResult> ReadSpaceScheduleAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadScheduleAsync(id, true, http, callers, page, ipLimits, limits);

    // The public schedule: the same classes anybody sees on the page of the teacher or of the space.
    private static async Task<IResult> ReadScheduleAsync(
        Guid id, bool isSpace, HttpContext http, ResolveFirstPartyCallerHandler callers, IMyTeachersPageReader page, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await page.ReadScheduleAsync(id, isSpace, http.RequestAborted), FirstPartyJson.Options);
    }

    private static TeacherContactDisclosureKind? ChannelOf(string channel) => channel switch
    {
        "phone" => TeacherContactDisclosureKind.Phone,
        "email" => TeacherContactDisclosureKind.Email,
        _ => null,
    };

    // A refusal of the domain goes out as its own code.
    private static async Task<IResult> AnswerAsync(Func<Task<IResult>> act)
    {
        try
        {
            return await act();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // Null returns the channel to the person's own setting for everybody.
    private sealed record ShareRequest(bool? Show);

    private sealed record FavoriteRequest(bool? Favorite);
}
