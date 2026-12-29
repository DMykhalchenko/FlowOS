// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record HideBannerCommand(PlatformActorId ActorId, HiddenBannerKind Kind, Guid SlotId, DateTimeOffset? AlarmSinceUtc);

// #7477 — records that a person closed a banner. Idempotent: closing the same episode twice is one row. A row is only ever of use until its
// class is over, so the person's rows older than the retention are dropped on the way (the list stays short without a sweeper) — except a profile
// reminder's, which is hidden for good (D52-P11), and the hint after a class, whose row is its 30 days of silence (D52-K24).
public sealed class HideBannerHandler
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    private static TimeSpan RetentionOf(HiddenBannerKind kind) =>
        kind == HiddenBannerKind.WaiterHint ? PlatformHiddenBanner.WaiterHintRest : Retention;

    private readonly IHiddenBannerRepository _repository;
    private readonly TimeProvider _clock;

    public HideBannerHandler(IHiddenBannerRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(HideBannerCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var banner = PlatformHiddenBanner.Create(command.ActorId, command.Kind, command.SlotId, command.AlarmSinceUtc, now);

        var existing = await _repository.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        var stale = existing.Where(b => !PlatformHiddenBanner.IsForGood(b.Kind) && now - b.HiddenAtUtc > RetentionOf(b.Kind)).ToList();
        if (stale.Count > 0)
            await _repository.RemoveRangeAsync(stale, cancellationToken).ConfigureAwait(false);

        if (!existing.Any(b => b.Kind == banner.Kind && b.SlotId == banner.SlotId && b.EpisodeTicks == banner.EpisodeTicks))
            await _repository.AddAsync(banner, cancellationToken).ConfigureAwait(false);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record GetHiddenBannersQuery(PlatformActorId ActorId);

public sealed class GetHiddenBannersHandler
{
    private readonly IHiddenBannerRepository _repository;

    public GetHiddenBannersHandler(IHiddenBannerRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<HiddenBannerDto>> HandleAsync(GetHiddenBannersQuery query, CancellationToken cancellationToken)
    {
        var rows = await _repository.GetByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        return rows.Select(HiddenBannerDto.From).ToList();
    }
}
