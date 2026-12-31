// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.FirstParty;

// «Мої абонементи» of the shell (#13905). The person is the token's: a membership none of their own cards is on answers as one that does not exist.
internal static class FirstPartyMembershipEndpoints
{
    private const int NameLength = 200;
    private const string NotFound = "membership.not_found";

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/memberships", ListAsync).AllowAnonymous();
        app.MapGet("/api/me/memberships/{id:guid}", ReadAsync).AllowAnonymous();
        app.MapPost("/api/me/memberships/{id:guid}/invites", InviteAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/memberships/{id:guid}/children", AddChildAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/memberships/{id:guid}/members/{memberId:guid}", RemoveMemberAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/memberships/{id:guid}/leave", LeaveAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await memberships.GetMineAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ReadAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await memberships.GetDetailAsync(caller.ActorId, id, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> InviteAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await AnswerAsync(async () =>
            Results.Json(new Dictionary<string, string> { ["code"] = await memberships.CreateInviteAsync(caller.ActorId, id, http.RequestAborted) }));
    }

    private static async Task<IResult> AddChildAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ChildRequest>(http) is not { Name: { Length: <= NameLength } name } || string.IsNullOrWhiteSpace(name))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        return await AnswerAsync(async () =>
        {
            await memberships.AddChildAsync(caller.ActorId, id, name, http.RequestAborted);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> RemoveMemberAsync(
        Guid id, Guid memberId, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : await RemoveAsync(memberships, caller, id, memberId, http.RequestAborted);
    }

    private static async Task<IResult> LeaveAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IStudentMembershipsClient memberships, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : await RemoveAsync(memberships, caller, id, null, http.RequestAborted);
    }

    private static Task<IResult> RemoveAsync(IStudentMembershipsClient memberships, FirstPartyCaller caller, Guid id, Guid? memberId, CancellationToken cancellationToken) =>
        AnswerAsync(async () =>
        {
            await memberships.RemoveMemberAsync(caller.ActorId, id, memberId, cancellationToken);
            return Results.NoContent();
        });

    // A refusal of the domain goes out as its own code.
    private static async Task<IResult> AnswerAsync(Func<Task<IResult>> act)
    {
        try
        {
            return await act();
        }
        catch (InvalidOperationException e) when (e.Message == NotFound)
        {
            return FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException e) when (e.Message.Contains('.', StringComparison.Ordinal) && !e.Message.Contains(' ', StringComparison.Ordinal))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private sealed record ChildRequest(string? Name);
}
