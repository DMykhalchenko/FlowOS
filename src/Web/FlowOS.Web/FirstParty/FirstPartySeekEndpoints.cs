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
    private const string OfSpace = "/api/me/catalogue/spaces/{slug}/request";
    private const string OfTeacher = "/api/me/catalogue/teachers/{slug}/request";

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/requests", ListAsync).AllowAnonymous();
        app.MapPost("/api/me/requests", SendAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/requests/{id:guid}", ReadSentAsync).AllowAnonymous();
        app.MapPost("/api/me/requests/{id:guid}/renew", RenewAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/requests/{id:guid}/withdraw", WithdrawAsync).AllowAnonymous().DisableAntiforgery();

        // The form of a link (#14038): whose it is, the request through it and what was sent.
        app.MapGet(OfSpace, ReadFormOfSpaceAsync).AllowAnonymous();
        app.MapPost(OfSpace, SendToSpaceAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet(OfSpace + "/{id:guid}", ReadSentToSpaceAsync).AllowAnonymous();
        app.MapGet(OfTeacher, ReadFormOfTeacherAsync).AllowAnonymous();
        app.MapPost(OfTeacher, SendToTeacherAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet(OfTeacher + "/{id:guid}", ReadSentToTeacherAsync).AllowAnonymous();
    }

    private static Task<IResult> ListAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySeekRequestsClient requests, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits,
            async caller => Results.Json(await requests.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options));

    private static Task<IResult> SendAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekRequestSender sender, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
        {
            if (await DraftAsync(http) is not { } draft)
                return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

            return Sent(await sender.SendAsync(caller.ActorId, draft, http.RequestAborted));
        });

    private static Task<IResult> ReadSentAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadSentThroughAsync(id, http, callers, seek, SeekTargetKind.General, "", flags, ipLimits, limits);

    private static Task<IResult> ReadFormOfSpaceAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadFormAsync(http, callers, seek, SeekTargetKind.Space, slug, flags, ipLimits, limits);

    private static Task<IResult> ReadFormOfTeacherAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadFormAsync(http, callers, seek, SeekTargetKind.Teacher, slug, flags, ipLimits, limits);

    private static Task<IResult> SendToSpaceAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        SendThroughAsync(http, callers, seek, SeekTargetKind.Space, slug, flags, ipLimits, limits);

    private static Task<IResult> SendToTeacherAsync(
        string slug, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        SendThroughAsync(http, callers, seek, SeekTargetKind.Teacher, slug, flags, ipLimits, limits);

    private static Task<IResult> ReadSentToSpaceAsync(
        string slug, Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadSentThroughAsync(id, http, callers, seek, SeekTargetKind.Space, slug, flags, ipLimits, limits);

    private static Task<IResult> ReadSentToTeacherAsync(
        string slug, Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        ReadSentThroughAsync(id, http, callers, seek, SeekTargetKind.Teacher, slug, flags, ipLimits, limits);

    private static Task<IResult> ReadFormAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, SeekTargetKind kind, string slug, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits,
            async _ => await seek.FindAsync(kind, slug, http.RequestAborted) is { } form ? Results.Json(form, FirstPartyJson.Options) : Absent());

    private static Task<IResult> SendThroughAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, SeekTargetKind kind, string slug, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
        {
            if (await DraftAsync(http) is not { } draft)
                return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

            return await seek.SendAsync(caller.ActorId, kind, slug, draft, http.RequestAborted) is { } id ? Sent(id) : Absent();
        });

    private static Task<IResult> ReadSentThroughAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, ISeekFormReader seek, SeekTargetKind kind, string slug, IReleaseFlagGate flags, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        AnswerAsync(http, callers, flags, ipLimits, limits, async caller =>
            await seek.GetSentAsync(caller.ActorId, kind, slug, id, http.RequestAborted) is { } sent
                ? Results.Json(sent, FirstPartyJson.Options)
                : Absent());

    // The converter reads a number as an enum too; one with no name is not a format or a level anyone can pick.
    private static async Task<SeekRequestDraft?> DraftAsync(HttpContext http) =>
        await FirstPartyApiEndpoints.BodyAsync<SeekRequestDraft>(http) is { Format: { } format } draft
        && Enum.IsDefined(format) && (draft.Level is not { } level || Enum.IsDefined(level)) ? draft : null;

    private static IResult Sent(Guid id) => Results.Json(new Dictionary<string, Guid> { ["id"] = id }, FirstPartyJson.Options);

    private static IResult Absent() => FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);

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
            return Absent();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }
}
