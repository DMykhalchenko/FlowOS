// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Scheduling;

// What the event wizard keeps in the circuit across «Активувати Pro» (#7373, D17-Q4): the dock key leaves for the tariff and what was typed is put back when the wizard opens
// again, the same way the premises wizard does it (PremisesWizardSession). Scoped: one circuit, one person; nothing here is written to a store.
public sealed class EventWizardSession
{
    public const string TariffHref = PremisesWizardSession.TariffHref;

    private (TenantId? Tenant, EventWizardModel Model, int Step)? _held;

    public void Hold(TenantId? tenant, EventWizardModel model, int step) => _held = (tenant, model, step);

    // Taken once, and only by the studio it was typed for: another studio's wizard opening in the same circuit finds none.
    public (EventWizardModel Model, int Step)? Take(TenantId? tenant)
    {
        var held = _held;
        _held = null;
        return held is { } h && h.Tenant == tenant ? (h.Model, h.Step) : null;
    }
}
