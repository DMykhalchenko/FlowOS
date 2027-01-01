// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Help;

namespace FlowOS.Web.FirstParty;

// The help of the shell (#14041): the articles the site publishes, the same for every person, and the classes «Чим допомогти?» offers the person of the token. The answer to «Чи допомогла стаття?» moves the counter of the site and keeps no person.
internal static class FirstPartyHelpEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/help", ReadAsync).AllowAnonymous();
        app.MapGet("/api/me/help/choice", ReadChoiceAsync).AllowAnonymous();
        app.MapPost("/api/me/help/{slug}/vote", VoteAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IHelpCatalogue articles, IHelpShotCatalogue shots, IClassCatalogueLinks classes, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null
            ? refusal!
            : Results.Json(HelpLibrary.Of(articles, shots, await classes.CatalogueExistsAsync(http.RequestAborted)), FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadChoiceAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IHelpChoiceClient choice, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await choice.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> VoteAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, IHelpCatalogue articles, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<HelpVoteRequest>(http) is not { Helpful: { } helpful })
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);
        // The slug becomes a label of the counter, so only a known one is counted.
        if (articles.Find(slug) is not { } article)
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);

        HelpTelemetry.RecordVote(article.Slug, helpful);
        return Results.NoContent();
    }

    private sealed record HelpVoteRequest(bool? Helpful);
}
