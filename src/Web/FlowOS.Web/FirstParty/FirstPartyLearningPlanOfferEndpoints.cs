// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.FirstParty;

// The learning plans of a teacher's or a space's page in the shell (#14065): what anybody sees there. The person who starts one is the token's.
internal static class FirstPartyLearningPlanOfferEndpoints
{
    public static void Map(WebApplication app)
    {
        MapPage(app, "teachers", PlanPageKind.Teacher);
        MapPage(app, "spaces", PlanPageKind.Space);
    }

    private static void MapPage(WebApplication app, string of, PlanPageKind page)
    {
        var route = $"/api/me/catalogue/{of}/{{slug}}/learning-plans";

        app.MapGet(route, (string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ILearningPlanOffersClient plans, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
            ReadAsync(page, slug, http, callers, plans, ipLimits, limits)).AllowAnonymous();
        app.MapPost(route + "/{planId:guid}/start", (string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, ILearningPlanOffersClient plans, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
            StartAsync(page, slug, planId, http, callers, plans, ipLimits, limits)).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        PlanPageKind page, string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ILearningPlanOffersClient plans, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        // The disciplines and the days of a series are named in the language of the app.
        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await plans.GetAsync(page, slug, caller.ActorId, http.RequestAborted));
    }

    private static async Task<IResult> StartAsync(
        PlanPageKind page, string slug, Guid planId, HttpContext http, ResolveFirstPartyCallerHandler callers, ILearningPlanOffersClient plans, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        try
        {
            return Answer(await plans.StartAsync(page, slug, planId, caller.ActorId, http.RequestAborted));
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private static IResult Answer<T>(T? told)
        where T : class =>
        told is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(told, FirstPartyJson.Options);
}
