// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.ValueObjects;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record RevokeTelegramAnnouncementChannelCommand(
    TenantId TenantId,
    TelegramAnnouncementChannelId ChannelId,
    PlatformActorId RevokedByActorId,
    string Reason);

// Any host of the tenant may revoke — not only whoever originally registered the channel (T1's own
// ruling, TelegramAnnouncementChannel.Revoke). A studio's announcement channel is the studio's, not the
// registering individual's, so any host must be able to take it down.
public sealed class RevokeTelegramAnnouncementChannelHandler
{
    private readonly ITelegramAnnouncementChannelRepository _repository;
    private readonly TimeProvider _clock;

    public RevokeTelegramAnnouncementChannelHandler(
        ITelegramAnnouncementChannelRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(RevokeTelegramAnnouncementChannelCommand command, CancellationToken cancellationToken)
    {
        var channel = await _repository
            .FindAsync(command.TenantId, command.ChannelId, cancellationToken)
            .ConfigureAwait(false);

        if (channel is null)
            throw new InvalidOperationException("telegram.announcement_channel.not_found");

        channel.Revoke(command.RevokedByActorId, command.Reason, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
