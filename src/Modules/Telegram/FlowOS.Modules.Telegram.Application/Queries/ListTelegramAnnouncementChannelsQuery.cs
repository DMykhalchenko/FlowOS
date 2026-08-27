// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public sealed record ListTelegramAnnouncementChannelsQuery(TenantId TenantId);

// For the Studio settings screen (T4, #4527) — lists every channel the tenant has ever registered,
// active and revoked alike, so the screen can show revocation history rather than only the live set.
public sealed class ListTelegramAnnouncementChannelsHandler
{
    private readonly ITelegramAnnouncementChannelRepository _repository;

    public ListTelegramAnnouncementChannelsHandler(ITelegramAnnouncementChannelRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<TelegramAnnouncementChannelDto>> HandleAsync(
        ListTelegramAnnouncementChannelsQuery query, CancellationToken cancellationToken)
    {
        var channels = await _repository.ListByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return channels.Select(TelegramAnnouncementChannelDto.From).ToList();
    }
}

public sealed record TelegramAnnouncementChannelDto(
    Guid Id,
    Guid TenantId,
    long TelegramChatId,
    string? ChatTitle,
    TelegramAnnouncementChannelStatus Status,
    PlatformActorId RegisteredByActorId,
    DateTimeOffset RegisteredAtUtc,
    PlatformActorId? RevokedByActorId,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReason)
{
    public static TelegramAnnouncementChannelDto From(TelegramAnnouncementChannel c) => new(
        c.Id.Value,
        c.TenantId.Value,
        c.TelegramChatId,
        c.ChatTitle,
        c.Status,
        c.RegisteredByActorId,
        c.RegisteredAtUtc,
        c.RevokedByActorId,
        c.RevokedAtUtc,
        c.RevocationReason);
}
