// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Public;
using FlowOS.Web.Support;

namespace FlowOS.Web.FirstParty;

// «Відгук про FlowOS» of the shell (#13942): the report of the token's person, taken in as the web's form is.
internal static class FirstPartyFeedbackEndpoints
{
    public static void Map(WebApplication app) =>
        // The same throttle as the web form (#4153): a report writes a row for the operator and a message to support, so the limit of a person is too wide for it.
        app.MapPost("/api/me/feedback", SendAsync).AllowAnonymous().DisableAntiforgery().RequireRateLimiting("feedback");

    private static async Task<IResult> SendAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, FeedbackIntake intake, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        // Duplicate is the operator's word, and a person of the form has always picked one of the three.
        if (await FirstPartyApiEndpoints.BodyAsync<FeedbackDraft>(http) is not { Kind: FeedbackKind.Bug or FeedbackKind.Complaint or FeedbackKind.Idea } draft
            || string.IsNullOrWhiteSpace(draft.Message) || draft.Message.Trim().Length > FeedbackSubmission.MaxMessageLength
            || draft.Screen?.Length > FeedbackSubmission.MaxScreenLength
            || draft.Space == Guid.Empty || (draft.HandOver && draft.Space is null))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Results.Json(await intake.TakeFromAppAsync(caller.ActorId, draft, http.RequestAborted), FirstPartyJson.Options);
    }
}
