// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

// #11698 (boards EventOwnerRented, EventOwnerRentedDraft) — «Камерний зал · Простір Дихання»: where a practitioner's own class in a rented hall is held, as the owner's sheet and the edit
// overview say it. A part that cannot be read is left out.
public static class RentedPlaceName
{
    public static string Join(string? hallName, string? spaceName) => string.Join(" · ", new[] { hallName, spaceName }.Where(part => !string.IsNullOrWhiteSpace(part)));

    public static async Task<string> ReadAsync(IServiceProvider scope, TenantId studio, HallId hall, CancellationToken cancellationToken)
    {
        var hallRow = await scope.GetRequiredService<IHallRepository>().FindAsync(hall, studio, cancellationToken).ConfigureAwait(false);
        var space = await scope.GetRequiredService<ITenantRepository>().FindAsync(studio, cancellationToken).ConfigureAwait(false);
        return Join(hallRow?.Name, space?.Name);
    }
}
