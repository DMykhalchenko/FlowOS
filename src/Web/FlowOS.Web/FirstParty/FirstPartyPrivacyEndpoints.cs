// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Privacy;

namespace FlowOS.Web.FirstParty;

// «Приватність» of the shell (#13964). The person is the token's. No route here deletes the account or returns the file with the person's data: the token lives for weeks, and both need the person at the web's own door.
internal static class FirstPartyPrivacyEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/privacy", ReadAsync).AllowAnonymous();
        app.MapPost("/api/me/privacy/copy", RequestCopyAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/privacy/correction", CorrectAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyPrivacyClient privacy, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await privacy.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> RequestCopyAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyPrivacyClient privacy, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : await AnswerAsync(() => privacy.RequestCopyAsync(caller.ActorId, http.RequestAborted));
    }

    private static async Task<IResult> CorrectAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyPrivacyClient privacy, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<CorrectionRequest>(http) is not { Text: { } text }
            || string.IsNullOrWhiteSpace(text) || text.Trim().Length > MyPrivacy.MaxCorrectionLength)
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        // The message to support begins with a word of the server («Запит на виправлення даних»).
        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return await AnswerAsync(() => privacy.CorrectAsync(caller.ActorId, text, http.RequestAborted));
    }

    private static async Task<IResult> AnswerAsync<T>(Func<Task<T>> act)
    {
        try
        {
            return Results.Json(await act(), FirstPartyJson.Options);
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private sealed record CorrectionRequest(string? Text);
}
