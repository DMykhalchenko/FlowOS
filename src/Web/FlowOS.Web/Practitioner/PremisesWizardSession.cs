// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Practitioner;

// What the premises wizard's hall mode keeps in the circuit across a trip out of it (#8274, owner 2026-10-22: «Активувати Pro» goes to the tariff and the values are not lost) and
// what it leaves for the next page. Scoped: one circuit, one person; nothing here is written to a store.
public sealed class PremisesWizardSession
{
    // The tariff, where «Активувати Pro» goes (board Tariff).
    public const string TariffHref = "/practitioner/settings";

    // The hall step and step 5 as typed, put back when the wizard opens again; taken once.
    public PremisesHallDraft? HallDraft { get; set; }

    // A hall was made and its terms were not saved (board NewSpaceNoRent): the page the wizard leaves for says so once. `Code` is the reason, when the domain gave one.
    public PremisesHallWithoutRent? HallWithoutRent { get; set; }

    // Taken once, and only by the studio it was typed for: another studio's wizard opening in the same circuit finds none.
    public PremisesHallDraft? TakeHallDraft(TenantId tenant)
    {
        var draft = HallDraft;
        HallDraft = null;
        return draft is not null && draft.Tenant == tenant ? draft : null;
    }

    public PremisesHallWithoutRent? TakeHallWithoutRent()
    {
        var notice = HallWithoutRent;
        HallWithoutRent = null;
        return notice;
    }
}

public sealed record PremisesHallDraft(
    TenantId Tenant,
    string Name,
    string Capacity,
    CroppedImage? Photo,
    string HourPrice,
    string EveningPrice,
    PremisesHoursChoice Hours,
    IReadOnlySet<Guid> FreeFor,
    ConfirmationMode Confirmation,
    string FreeCancel,
    string? ReturnUrl = null);

public sealed record PremisesHallWithoutRent(Guid HallId, string? Code);
