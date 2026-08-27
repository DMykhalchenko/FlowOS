// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed record ConfirmTelegramAnnouncementChannelCommand(
    TenantId TenantId,
    string Code,
    long ConfirmingTelegramUserId,
    long TelegramChatId,
    string? ChatTitle);

// The /confirm side of #4527: a group admin redeems a code a HOST issued from Studio settings, and this
// is where the two halves of that proof come together — the code proves the holder is a tenant host
// (TelegramGroupLinkCode.Consume's own already_used/expired guards, from T1), and the live
// GetChatMemberAsync call proves the person who actually typed /confirm in THIS group is one of its
// admins. Neither half alone is enough: a leaked code should not let a stranger register someone else's
// group, and being an admin of some group proves nothing about holding a real code.
public sealed class ConfirmTelegramAnnouncementChannelHandler
{
    private readonly ITelegramGroupLinkCodeRepository _codes;
    private readonly ITelegramAnnouncementChannelRepository _channels;
    private readonly ITelegramBotApiPort _botApi;
    private readonly TimeProvider _clock;

    public ConfirmTelegramAnnouncementChannelHandler(
        ITelegramGroupLinkCodeRepository codes,
        ITelegramAnnouncementChannelRepository channels,
        ITelegramBotApiPort botApi,
        TimeProvider clock)
    {
        _codes = codes;
        _channels = channels;
        _botApi = botApi;
        _clock = clock;
    }

    public async Task HandleAsync(ConfirmTelegramAnnouncementChannelCommand command, CancellationToken cancellationToken)
    {
        var linkCode = await _codes
            .FindByCodeAsync(command.TenantId, command.Code, cancellationToken)
            .ConfigureAwait(false);

        if (linkCode is null)
            throw new InvalidOperationException("telegram.group_link_code_not_found");

        // Verify group-admin-ness live, BEFORE touching the code at all: a refusal here must leave the
        // code untouched and still redeemable — e.g. so the host can hand it to the actual admin instead.
        var status = await _botApi
            .GetChatMemberAsync(command.TenantId, command.TelegramChatId, command.ConfirmingTelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (status is not (TelegramChatMemberStatus.Creator or TelegramChatMemberStatus.Administrator))
            throw new InvalidOperationException("telegram.announcement_channel.confirmer_not_group_admin");

        // Defensive only — see ITelegramAnnouncementChannelRepository for the actual race-safe guarantee
        // (T3's partial unique index). Checked BEFORE consuming the code, same reasoning as the admin
        // check above: an ordinary "someone already registered this chat" is not the code's fault, and
        // must not burn a valid, unused credential the host would otherwise still be able to use elsewhere
        // (caught in review — the first version consumed the code first, so this exact failure permanently
        // spent a good code on a refusal that had nothing to do with it).
        var existingChannel = await _channels
            .FindActiveByChatIdAsync(command.TenantId, command.TelegramChatId, cancellationToken)
            .ConfigureAwait(false);

        if (existingChannel is not null)
            throw new InvalidOperationException("telegram.announcement_channel.chat_already_registered");

        var now = _clock.GetUtcNow();

        // The aggregate enforces single-use; this call throws already_used/expired directly (T1).
        var registeredByActorId = linkCode.Consume(now);

        // #2591's same lost-race contract, reused verbatim: a truly simultaneous redemption of this code
        // is indistinguishable from "already used" once it has lost.
        var saved = await _codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (!saved)
            throw new InvalidOperationException("telegram.group_link_code_already_used");

        var channel = TelegramAnnouncementChannel.Register(
            command.TenantId, command.TelegramChatId, command.ChatTitle, registeredByActorId, now);

        await _channels.AddAsync(channel, cancellationToken).ConfigureAwait(false);
        await _channels.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
