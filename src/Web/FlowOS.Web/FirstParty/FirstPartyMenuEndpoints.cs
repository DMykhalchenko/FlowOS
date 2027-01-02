// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Feed;
using FlowOS.Web.Shell;

namespace FlowOS.Web.FirstParty;

// «Меню» of the shell (#13900): the places of the web's sheet and its search. The person is the token's, and the space and the roles are the ones a sign-in would give them; no request names any.
internal static class FirstPartyMenuEndpoints
{
    private const int QueryLength = 100;

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/menu", ReadAsync).AllowAnonymous();
        app.MapGet("/api/me/menu/cells", ReadCellsAsync).AllowAnonymous();
        app.MapPost("/api/me/menu/search", SearchAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMenuReader menus, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await principals.ReadAsync(caller.ActorId) is { } person ? await menus.ReadAsync(person, http.RequestAborted) : PersonMenu.Empty, FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadCellsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMenuSearch search, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await principals.ReadAsync(caller.ActorId) is { } person ? await search.GetCellsAsync(person, http.RequestAborted) : [], FirstPartyJson.Options);
    }

    private static async Task<IResult> SearchAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, MenuSearchReader search, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<SearchRequest>(http) is not { Query: { Length: <= QueryLength } query } || string.IsNullOrWhiteSpace(query))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await principals.ReadAsync(caller.ActorId) is { } person ? await search.SearchRowsAsync(person, query, http.RequestAborted) : [], FirstPartyJson.Options);
    }

    private sealed record SearchRequest(string? Query);
}
