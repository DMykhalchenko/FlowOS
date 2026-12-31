// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.FirstParty;

// «Мої запити» of the shell (#13932). The person is the token's, and the handlers refuse a request that is not theirs, so another person's answers as one that does not exist.
internal static class FirstPartySeekEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/requests", ListAsync).AllowAnonymous();
        app.MapPost("/api/me/requests", SendAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/requests/{id:guid}/renew", RenewAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/requests/{id:guid}/withdraw", WithdrawAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static Task<IResult> ListAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySeekRequestsClient requests, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits,
            async caller => Results.Json(await requests.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options));

    private static Task<IResult> SendAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekRequestSender sender, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
        {
            // The converter reads a number as an enum too; one with no name is not a format or a level anyone can pick.
            if (await FirstPartyApiEndpoints.BodyAsync<SeekRequestDraft>(http) is not { Format: { } format } draft
                || !Enum.IsDefined(format) || (draft.Level is { } level && !Enum.IsDefined(level)))
                return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

            var id = await sender.SendAsync(caller.ActorId, draft, http.RequestAborted);
            return Results.Json(new Dictionary<string, Guid> { ["id"] = id }, FirstPartyJson.Options);
        });

    private static Task<IResult> RenewAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMySeekRequestsClient requests, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
        {
            await requests.RenewAsync(caller.ActorId, id, http.RequestAborted);
            return Results.NoContent();
        });

    private static Task<IResult> WithdrawAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IMySeekRequestsClient requests, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
        {
            await requests.WithdrawAsync(caller.ActorId, id, http.RequestAborted);
            return Results.NoContent();
        });

    private static async Task<IResult> AnswerAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits, Func<FirstPartyCaller, Task<IResult>> act)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (!flags.IsEnabled(ReleaseFlags.RelationshipsSeek))
            return FirstPartyApiEndpoints.Refused(SeekRequestsOff.Error, StatusCodes.Status404NotFound);

        // The names of the disciplines are the server's.
        FirstPartyApiEndpoints.SpeakAsAsked(http);
        try
        {
            return await act(caller);
        }
        catch (InvalidOperationException e) when (e.Message == DomainErrorCodes.Relationships.InterestRequestNotFound)
        {
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }
}
