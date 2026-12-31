// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.DeveloperPlatform;

namespace FlowOS.Web.FirstParty;

// «Заняття» of the shell (#13990): what the public page /classes… is drawn from, the same for every person. An address the site answers with «not found» is a 404 here too.
internal static class FirstPartyClassesEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/classes", ReadPageAsync).AllowAnonymous();
        app.MapGet("/api/me/classes/calendar", ReadCalendarAsync).AllowAnonymous();
        app.MapGet("/api/me/classes/peek", ReadPeekAsync).AllowAnonymous();
    }

    private static async Task<IResult> ReadPageAsync(
        string? city, string? group, string? district, HttpContext http, ResolveFirstPartyCallerHandler callers, IClassCatalogueReader classes,
        ICityReference cities, ICatalogueReader catalogue, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(ClassCatalogueTarget.TryParse(city, group, district, cities, catalogue) is { } target ? await classes.ReadPageAsync(target, http.RequestAborted) : null);
    }

    private static async Task<IResult> ReadCalendarAsync(
        string? city, string? group, string? district, HttpContext http, ResolveFirstPartyCallerHandler callers, IClassCatalogueReader classes,
        ICityReference cities, ICatalogueReader catalogue, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(ClassCatalogueTarget.TryParse(city, group, district, cities, catalogue) is { } target ? await classes.ReadCalendarAsync(target, http.RequestAborted) : null);
    }

    // One of the two names the preview: the teacher's page or the space's.
    private static async Task<IResult> ReadPeekAsync(
        string? teacher, string? space, HttpContext http, ResolveFirstPartyCallerHandler callers, IClassCatalogueReader classes, IReleaseFlagGate flags,
        PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (string.IsNullOrWhiteSpace(teacher) == string.IsNullOrWhiteSpace(space))
            return FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        var subject = string.IsNullOrWhiteSpace(teacher)
            ? new ClassCataloguePeekSubject(ClassCataloguePeekKind.Space, space!.Trim())
            : new ClassCataloguePeekSubject(ClassCataloguePeekKind.Teacher, teacher.Trim());
        // The site has a preview only on a page of the catalogue, and until the release there is none.
        return Answer(flags.IsEnabled(ReleaseFlags.ClassesCatalogue) ? await classes.ReadPeekAsync(subject, http.RequestAborted) : null);
    }

    private static IResult Answer<T>(T? read) where T : class =>
        read is null ? FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound) : Results.Json(read, FirstPartyJson.Options);
}
