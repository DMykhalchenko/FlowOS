// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #7477, DEC-273 (D26-C3, D26-K1) — the banners a person closed with ✕ «Сховати» in «Актуальне»: kept on the person, so a closed banner stays closed on every device until the next event.
public interface IHiddenBannerClient
{
    Task<IReadOnlyList<HiddenBannerDto>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task HideAsync(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, DateTimeOffset? alarmSinceUtc, CancellationToken cancellationToken);
}
