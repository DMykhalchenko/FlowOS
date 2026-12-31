// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Student;

namespace FlowOS.Web.FirstParty;

// «Дисципліни» of the shell (#13938). The person is the token's.
internal static class FirstPartyDisciplineEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/disciplines", ReadAsync).AllowAnonymous();
        app.MapPut("/api/me/disciplines", SaveAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyDisciplinesClient disciplines, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await disciplines.ReadAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> SaveAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyDisciplinesClient disciplines, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ChoiceRequest>(http) is not { Chosen: { } chosen })
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        // The profile keeps the words it is given, so only those of the catalogue, or ones the person already has, are let in.
        var known = await disciplines.ReadAsync(caller.ActorId, http.RequestAborted);
        var words = known.Disciplines.Select(d => d.Key).Concat(known.Chosen).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (chosen.Any(c => c is null || !words.Contains(c)))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        try
        {
            await disciplines.SaveAsync(caller.ActorId, [.. chosen.Distinct(StringComparer.OrdinalIgnoreCase)], http.RequestAborted);
            return Results.NoContent();
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private sealed record ChoiceRequest(IReadOnlyList<string>? Chosen);
}
