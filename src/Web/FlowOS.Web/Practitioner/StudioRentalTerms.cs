// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Web.Leasing;

namespace FlowOS.Web.Practitioner;

// DEC-381 — how the premises wizard writes the terms of a hall: the RULES live once, on the studio's row, and a hall's row carries its two prices and whether it is for rent. The
// studio's row never makes a hall rentable (owner, 2026-10-26), so a hall that is not for rent needs no row at all. In this order: (1) a studio with no row of its own gets one from the form —
// its rules and its prices, saved not for rent; a studio that has its row keeps it, and what the form says about the rules is not written over it. (2) A hall that IS for rent gets
// a row of its own — its prices and its rentability; a hall «Без оренди» follows the studio's row and gets none.
public static class StudioRentalTerms
{
    public static async Task SaveForHallAsync(
        IRentalTermsClient terms, TenantId tenantId, Guid hallId, RentalTermsForm form, CancellationToken cancellationToken)
    {
        var studio = await terms.GetAsync(tenantId, null, cancellationToken).ConfigureAwait(false);
        if (studio is null)
            await terms.SaveAsync(tenantId, form with { HallId = null, IsRentable = false }, cancellationToken).ConfigureAwait(false);

        if (!form.IsRentable)
            return;

        await terms.SaveAsync(tenantId, form with { HallId = hallId }, cancellationToken).ConfigureAwait(false);
    }
}
