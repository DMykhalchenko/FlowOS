// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class DropNotificationPreferencesOnMergeHandler
{
    // The recipient scheme this module shares with the Web layer (NotificationsAdminClient's
    // ParseTypedId): a platform-actor-addressed preference row is "actor:<guid>", never bare.
    private const string ActorRecipientPrefix = "actor:";

    private readonly INotificationPreferenceRepository _tenantScopedRepository;
    private readonly IPlatformNotificationPreferenceRepository _platformPreferenceRepository;
    private readonly IQuietHoursRepository _quietHoursRepository;
    private readonly IDigestPreferenceRepository _digestPreferenceRepository;
    private readonly IHiddenBannerRepository _hiddenBannerRepository;
    private readonly ICountdownPreferenceRepository _countdownRepository;

    public DropNotificationPreferencesOnMergeHandler(
        INotificationPreferenceRepository tenantScopedRepository,
        IPlatformNotificationPreferenceRepository platformPreferenceRepository,
        IQuietHoursRepository quietHoursRepository,
        IDigestPreferenceRepository digestPreferenceRepository,
        IHiddenBannerRepository hiddenBannerRepository,
        ICountdownPreferenceRepository countdownRepository)
    {
        _tenantScopedRepository = tenantScopedRepository;
        _platformPreferenceRepository = platformPreferenceRepository;
        _quietHoursRepository = quietHoursRepository;
        _digestPreferenceRepository = digestPreferenceRepository;
        _hiddenBannerRepository = hiddenBannerRepository;
        _countdownRepository = countdownRepository;
    }

    // Reads every retired-side row fresh on every call and deletes exactly what is still there, so a
    // redelivery of the same PlatformAccountsMerged (at-least-once, ADR-0015) finds nothing left the
    // second time and no-ops for each of the record shapes independently — the same idempotency
    // shape DEC-137 §6 requires of every sibling consumer. The survivor's own rows are never read or
    // touched: this step is a drop, not a move, for all of them.
    public async Task HandleAsync(DropNotificationPreferencesOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var anyChange = false;

        var retiredRecipientId = ActorRecipientPrefix + command.RetiredAccountId;
        var tenantScopedRows = await _tenantScopedRepository
            .GetByRecipientAcrossTenantsAsync(retiredRecipientId, cancellationToken)
            .ConfigureAwait(false);
        if (tenantScopedRows.Count > 0)
        {
            await _tenantScopedRepository.RemoveRangeAsync(tenantScopedRows, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        var platformPreferenceRows = await _platformPreferenceRepository
            .GetByActorAsync(retiredActorId, cancellationToken)
            .ConfigureAwait(false);
        if (platformPreferenceRows.Count > 0)
        {
            await _platformPreferenceRepository.RemoveRangeAsync(platformPreferenceRows, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        var quietHours = await _quietHoursRepository.FindAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (quietHours is not null)
        {
            await _quietHoursRepository.RemoveAsync(quietHours, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        var digestPreference = await _digestPreferenceRepository.FindAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (digestPreference is not null)
        {
            await _digestPreferenceRepository.RemoveAsync(digestPreference, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        var hiddenBanners = await _hiddenBannerRepository.GetByActorAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (hiddenBanners.Count > 0)
        {
            await _hiddenBannerRepository.RemoveRangeAsync(hiddenBanners, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        var countdown = await _countdownRepository.FindAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (countdown is not null)
        {
            await _countdownRepository.RemoveAsync(countdown, cancellationToken).ConfigureAwait(false);
            anyChange = true;
        }

        // Not every merged pair has a retired-side row to drop in every one of the shapes — a
        // no-op, not a refusal. All the repositories share one DbContext per outbox-handler scope, so
        // saving through any one of them flushes every tracked removal above in a single round trip.
        if (anyChange)
            await _tenantScopedRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
