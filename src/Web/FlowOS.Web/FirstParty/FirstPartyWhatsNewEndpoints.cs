// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.WhatsNew;

namespace FlowOS.Web.FirstParty;

// «Що нового» of the shell (#13970). The person is the token's; the visit is marked by a route of its own, so a read that is repeated or prefetched clears no dot.
internal static class FirstPartyWhatsNewEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/whats-new", ReadAsync).AllowAnonymous();
        app.MapPost("/api/me/whats-new/viewed", MarkAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ReadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyWhatsNewClient news, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Results.Json(await news.GetAsync(caller.ActorId, http.RequestAborted), FirstPartyJson.Options);
    }

    private static async Task<IResult> MarkAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IMyWhatsNewClient news, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        await news.MarkViewedAsync(caller.ActorId, http.RequestAborted);
        return Results.NoContent();
    }
}
