// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Web.Leasing;

namespace FlowOS.Web.Practitioner;

// DEC-381 — how the premises wizard writes the terms of a hall: the RULES live once, on the studio's row, and a hall's row carries its two prices and whether it is for rent.
// So, in this order: (1) a studio with no row of its own gets one from the form — its rules and its prices, and NOT for rent itself (a studio row that were would turn on every
// hall that has no row of its own, past the plan's quota); a studio that has its row keeps it, and what the form says about the rules is not written over it. (2) The hall gets a row
// of its own only when it differs from what it would follow: it is for rent (the studio's row is not), or its prices differ from the studio's, or it is switched off where the studio's is on.
public static class StudioRentalTerms
{
    public static async Task SaveForHallAsync(
        IRentalTermsClient terms, TenantId tenantId, Guid hallId, RentalTermsForm form, CancellationToken cancellationToken)
    {
        var studio = await terms.GetAsync(tenantId, null, cancellationToken).ConfigureAwait(false);
        if (studio is null)
            await terms.SaveAsync(tenantId, form with { HallId = null, IsRentable = false }, cancellationToken).ConfigureAwait(false);

        var studioRentable = studio?.IsRentable ?? false;
        var followsTheStudio = form.IsRentable == studioRentable
            && (!form.IsRentable || (studio is not null && form.HourPriceKopecks == studio.HourPriceKopecks && form.EveningPriceKopecks == studio.EveningPriceKopecks));
        if (followsTheStudio)
            return;

        await terms.SaveAsync(tenantId, form with { HallId = hallId }, cancellationToken).ConfigureAwait(false);
    }
}
