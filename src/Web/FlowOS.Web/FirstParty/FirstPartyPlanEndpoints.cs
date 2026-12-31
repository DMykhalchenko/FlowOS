// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.FirstParty;

// «Мої плани» of the shell (#13921). The person is the token's: whose plan it is comes from the caller's own list, never from the request, so another person's plan answers as one that does not exist.
internal static class FirstPartyPlanEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/plans", ListAsync).AllowAnonymous();
        app.MapGet("/api/me/plans/{id:guid}", ReadAsync).AllowAnonymous();
        app.MapPost("/api/me/plans/{id:guid}/steps/{stepId:guid}/complete", CompleteStepAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/plans/{id:guid}/withdraw", WithdrawAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/plan-paths/{pathId:guid}/steps", StepsAsync).AllowAnonymous();
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await enrollments.GetEnrollmentsForActorAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static Task<IResult> ReadAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        OfOwnAsync(http, callers, enrollments, ipLimits, limits, p => p.EnrollmentId == id,
            async plan => Results.Json(await enrollments.GetProgressAsync(plan.PlanOwner, id, http.RequestAborted), FirstPartyJson.Options));

    private static Task<IResult> CompleteStepAsync(
        Guid id, Guid stepId, HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        OfOwnAsync(http, callers, enrollments, ipLimits, limits, p => p.EnrollmentId == id,
            async plan => Results.Json(await enrollments.MarkStepCompleteAsync(plan.PlanOwner, id, stepId, http.RequestAborted), FirstPartyJson.Options));

    private static Task<IResult> WithdrawAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        OfOwnAsync(http, callers, enrollments, ipLimits, limits, p => p.EnrollmentId == id,
            async plan => Results.Json(await enrollments.WithdrawAsync(plan.PlanOwner, id, http.RequestAborted), FirstPartyJson.Options));

    private static Task<IResult> StepsAsync(
        Guid pathId, HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, IPlanStepsReader steps, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        OfOwnAsync(http, callers, enrollments, ipLimits, limits, p => p.LearningPathId == pathId,
            async plan => Results.Json(await steps.GetStepsAsync(plan.PlanOwner, pathId, http.RequestAborted) ?? [], FirstPartyJson.Options));

    private static async Task<IResult> OfOwnAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IEnrollmentClient enrollments, PublicApiLimits ipLimits, FirstPartyLimits limits,
        Func<StudentEnrollmentSummary, bool> asked, Func<StudentEnrollmentSummary, Task<IResult>> answer)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if ((await enrollments.GetEnrollmentsForActorAsync(caller.ActorId, http.RequestAborted)).FirstOrDefault(asked) is not { } plan)
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);

        try
        {
            return await answer(plan);
        }
        catch (InvalidOperationException e) when (e.Message == DomainErrorCodes.Enrollment.NotFound)
        {
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }
}
