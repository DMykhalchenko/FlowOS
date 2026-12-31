// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Settings;

namespace FlowOS.Web.FirstParty;

// «Безпека» of the shell (#13952). The person is the token's. There is no route here that changes a way to sign in: the token lives for weeks, and such a change needs the person at the web's own door.
internal static class FirstPartySecurityEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/security", ReadAsync).AllowAnonymous();
        app.MapPut("/api/me/security/sharing", ShareAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySecurityClient security, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await security.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> ShareAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMySecurityClient security, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ShareRequest>(http) is not { Channel: { } channel, Audience: { } audience, Shared: { } shared }
            || channel is not (TeacherContactDisclosureKind.Phone or TeacherContactDisclosureKind.Email) || !Enum.IsDefined(audience))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        try
        {
            return Results.Json(await security.ShareAsync(caller.ActorId, channel, audience, shared, http.RequestAborted), FirstPartyJson.Options);
        }
        catch (InvalidOperationException e) when (DomainErrorLocalizer.IsDomainErrorCode(e.Message))
        {
            return FirstPartyApiEndpoints.Refused(e.Message, StatusCodes.Status409Conflict);
        }
    }

    private sealed record ShareRequest(TeacherContactDisclosureKind? Channel, ContactAudience? Audience, bool? Shared);
}
