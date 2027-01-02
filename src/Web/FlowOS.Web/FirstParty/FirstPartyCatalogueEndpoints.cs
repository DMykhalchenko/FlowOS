// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Platform;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.FirstParty;

// «Знайти» of the shell (#13973): the public catalogue, the same for every person. The token's person only puts their own city first.
// The lists are asked with a body: every discipline of the catalogue chosen at once is longer than an address may be.
internal static class FirstPartyCatalogueEndpoints
{
    // Twenty windows of the page. The answer at the limit says there is no more, so the key «Показати ще» goes.
    internal const int MaxRows = 480;

    // What one request may name: the whole discipline catalogue fits.
    private const int MaxNames = 1000;

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/catalogue", ReadOptionsAsync).AllowAnonymous();
        app.MapGet("/api/me/catalogue/totals", ReadTotalsAsync).AllowAnonymous();
        app.MapPost("/api/me/catalogue/teachers", ReadTeachersAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/catalogue/teachers/{slug}", ReadTeacherAsync).AllowAnonymous();
        app.MapPost("/api/me/catalogue/spaces", ReadSpacesAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/catalogue/spaces/{slug}", ReadSpaceAsync).AllowAnonymous();
        app.MapGet("/api/me/catalogue/spaces/{slug}/classes", ReadSpaceClassesAsync).AllowAnonymous();
        app.MapGet("/api/me/catalogue/teachers/{slug}/pages/{page}", ReadTeachersPageAsync).AllowAnonymous();
        app.MapGet("/api/me/catalogue/spaces/{slug}/pages/{page}", ReadSpacesPageAsync).AllowAnonymous();
        app.MapPut("/api/me/catalogue/spaces/{slug}/favorite", FavoriteSpaceAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/catalogue/spaces/{slug}/propose", ProposeToSpaceAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/catalogue/schedule", ReadScheduleAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadOptionsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IDirectoryReader directory, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await directory.ReadOptionsAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadTotalsAsync(
        string? locality, HttpContext http, ResolveFirstPartyCallerHandler callers, IDirectoryReader directory, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await directory.ReadTotalsAsync(Named(locality), http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadTeachersAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IDirectoryReader directory, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<DirectoryTeachersRequest>(http) is not { Disciplines.Count: <= MaxNames, Take: > 0 } asked)
            return Invalid();

        var take = Math.Min(asked.Take, MaxRows);
        var read = await directory.ReadTeachersAsync(asked with { Locality = Named(asked.Locality), Name = Named(asked.Name), Take = take }, http.RequestAborted);
        return Results.Json(read with { HasMore = read.HasMore && take < MaxRows }, FirstPartyJson.Options);
    }

    // The page of one teacher (#13988): what anybody sees at /p/{slug}, with whether the caller has them «В обраному».
    private static async Task<IResult> ReadTeacherAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeacherPageReader teachers, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return await teachers.ReadAsync(slug, caller.ActorId, http.RequestAborted) is { } page
            ? Results.Json(page, FirstPartyJson.Options)
            : Absent();
    }

    private static Task<IResult> ReadTeachersPageAsync(
        string slug, string page, HttpContext http, ResolveFirstPartyCallerHandler callers, IContentPageReader pages, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadWrittenPageAsync(new ContentPageAddress(OfTeacher: true, slug, page), http, callers, pages, ipLimits, limits);

    private static Task<IResult> ReadSpacesPageAsync(
        string slug, string page, HttpContext http, ResolveFirstPartyCallerHandler callers, IContentPageReader pages, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadWrittenPageAsync(new ContentPageAddress(OfTeacher: false, slug, page), http, callers, pages, ipLimits, limits);

    // A page the teacher or the space wrote (#14059): what anybody reads at its address on the site.
    private static async Task<IResult> ReadWrittenPageAsync(
        ContentPageAddress address, HttpContext http, ResolveFirstPartyCallerHandler callers, IContentPageReader pages, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return await pages.ReadAsync(address, caller.ActorId, http.RequestAborted) is { } page
            ? Results.Json(page, FirstPartyJson.Options)
            : Absent();
    }

    private static async Task<IResult> ReadSpacesAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IDirectoryReader directory, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<DirectorySpacesRequest>(http) is not { Amenities.Count: <= MaxNames, Disciplines.Count: <= MaxNames, Take: > 0 } asked)
            return Invalid();

        var take = Math.Min(asked.Take, MaxRows);
        var read = await directory.ReadSpacesAsync(asked with { Locality = Named(asked.Locality), Take = take }, http.RequestAborted);
        return Results.Json(read with { HasMore = read.HasMore && take < MaxRows }, FirstPartyJson.Options);
    }

    // The page of one space (#13999): what anybody sees at /s/{slug}, with whether the caller has it «В обраному».
    private static async Task<IResult> ReadSpaceAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISpacePageReader spaces, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return await spaces.ReadAsync(slug, caller.ActorId, http.RequestAborted) is { } page ? Results.Json(page, FirstPartyJson.Options) : Absent();
    }

    // The full schedule of one space (#14047): the classes of /s/{slug}/classes between two moments, and with `head` what the page says about the space.
    private static async Task<IResult> ReadSpaceClassesAsync(
        string slug, DateTimeOffset? from, DateTimeOffset? to, bool? head, HttpContext http, ResolveFirstPartyCallerHandler callers, ISpaceClassesReader classes, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (from is not { } start || to is not { } end || end <= start || end - start > TimeSpan.FromDays(ISpaceClassesReader.MaxDays))
            return Invalid();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return await classes.ReadAsync(slug, start.ToUniversalTime(), end.ToUniversalTime(), head == true, caller.ActorId, http.RequestAborted) is { } read ? Results.Json(read, FirstPartyJson.Options) : Absent();
    }

    private static async Task<IResult> FavoriteSpaceAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISpacePageReader spaces, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<FavoriteSpaceRequest>(http) is not { Favorite: { } favorite })
            return Invalid();

        try
        {
            return await spaces.SetFavoriteAsync(slug, caller.ActorId, favorite, http.RequestAborted) ? Results.NoContent() : Absent();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // «Запропонувати заняття» (#14074): a request of the token's person to a teacher of this space, named by the key its page gave.
    private static async Task<IResult> ProposeToSpaceAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISpaceRequestSender sender, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        // The converter reads a number as an enum too; one with no name is not a format anyone can pick.
        if (await FirstPartyApiEndpoints.BodyAsync<SpaceRequestDraft>(http) is not { Format: { } format } draft || !Enum.IsDefined(format) || string.IsNullOrWhiteSpace(draft.What))
            return Invalid();

        // The teacher reads the format in the language of the person who sends it.
        FirstPartyApiEndpoints.SpeakAsAsked(http);
        try
        {
            return await sender.SendAsync(slug, caller.ActorId, draft, http.RequestAborted) ? Results.NoContent() : Absent();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    // The public schedule: the classes anybody sees on the page of the teacher or of the space. The ids come from the caller, so a space the catalogue does not list is left out.
    private static async Task<IResult> ReadScheduleAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IDirectoryReader directory, IPublicStudioDirectoryClient studios, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<DirectoryScheduleRequest>(http) is not { Teachers.Count: <= MaxRows, Spaces.Count: <= MaxRows } asked)
            return Invalid();

        if (asked.Spaces.Count > 0)
        {
            var listed = (await studios.GetListableTenantIdsAsync(null, http.RequestAborted)).Select(t => t.Value).ToHashSet();
            asked = asked with { Spaces = [.. asked.Spaces.Where(listed.Contains)] };
        }

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await directory.ReadScheduleAsync(asked, http.RequestAborted), FirstPartyJson.Options);
    }

    private static string? Named(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IResult Absent() => FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);

    private static IResult Invalid() => FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

    private sealed record FavoriteSpaceRequest(bool? Favorite);
}
