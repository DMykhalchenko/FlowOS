// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Geo;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

// D52-P8 (#7444, owner 09.11 22:09): the «Де» of a class in a letter or a Telegram message — «Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх» for an in-person class (hall,
// then the space's address and its «Уточнення»; a part that is empty is not added), «онлайн» for one with no hall, as before. One text for every channel. Used by the
// booking confirmation and by the reminder before the class; the cancellation names no address (nobody goes to a cancelled class).
internal sealed class ClassWhereLine
{
    private readonly IHallRepository _halls;
    private readonly ITenantRepository _tenants;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ClassWhereLine(IHallRepository halls, ITenantRepository tenants, IStringLocalizer<SharedResource> localizer)
    {
        _halls = halls;
        _tenants = tenants;
        _localizer = localizer;
    }

    public async Task<string?> ResolveAsync(ScheduleSlot? slot, TenantId tenantId, CancellationToken cancellationToken)
    {
        if (slot is null)
            return null;

        if (slot.HallId is not { } hallId)
        {
            using var culture = NotificationCulture.Render();
            return _localizer["Notifications.Where.Online"].Value;
        }

        var hall = await _halls.FindAsync(hallId, tenantId, cancellationToken).ConfigureAwait(false);
        var tenant = await _tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var address = SpaceAddress.Line(tenant?.StreetAddress, tenant?.AddressLocality, tenant?.AddressNote);

        var parts = new[] { hall?.Name, address }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()).ToArray();
        return parts.Length == 0 ? null : string.Join(SpaceAddress.NoteSeparator, parts);
    }
}
