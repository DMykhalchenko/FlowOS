// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Practitioner;

internal static class PractitionerDiscoveryEndpoints
{
    internal static IEndpointRouteBuilder MapPractitionerDiscoveryEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/practitioners").AllowAnonymous();

        group.MapGet("/search", async (
            [Microsoft.AspNetCore.Mvc.FromQuery] string? disciplines,
            [Microsoft.AspNetCore.Mvc.FromQuery] string? element,
            [Microsoft.AspNetCore.Mvc.FromQuery] int pageSize = 20,
            [Microsoft.AspNetCore.Mvc.FromQuery] int pageOffset = 0,
            SearchPractitionersHandler handler = default!,
            CancellationToken ct = default) =>
        {
            var disciplineList = string.IsNullOrWhiteSpace(disciplines)
                ? null
                : disciplines.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                             .ToList();

            var results = await handler.HandleAsync(
                new SearchPractitionersQuery(disciplineList, element, pageSize, pageOffset), ct);

            if (results.Count == 0)
                return Results.NotFound(new { error = "practitioner.no_results" });

            return Results.Ok(new
            {
                items = results,
                pageOffset,
                pageSize,
                count = results.Count
            });
        });

        group.MapGet("/by-discipline/{disciplineName}", async (
            string disciplineName,
            [Microsoft.AspNetCore.Mvc.FromQuery] int skip = 0,
            [Microsoft.AspNetCore.Mvc.FromQuery] int take = 20,
            GetPractitionersByDisciplineHandler handler = default!,
            CancellationToken ct = default) =>
        {
            var results = await handler.HandleAsync(
                new GetPractitionersByDisciplineQuery(disciplineName, skip, take), ct);

            return results.Count == 0
                ? Results.NotFound(new { error = "practitioner.no_results" })
                : Results.Ok(results);
        });

        return app;
    }
}
