// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application;

// #4527 — deliberately NOT an overload of INotificationSender. That interface speaks to a PERSON's own
// chat (a template key is a free-form string, and every existing caller ultimately resolves a recipient
// carrying a ClientId/PlatformActorId/booking/payment/attendance id somewhere upstream). A studio's
// announcement channel is a GROUP the studio owns, not anyone's private notification chat, and nothing
// that flows through this interface may name a person: the template key is the closed T1 enum, not a
// string, so a caller cannot smuggle a person-shaped notion of "announcement" past this boundary the way
// a free-form key would let it.
public interface ITelegramAnnouncementSender
{
    Task SendAsync(
        TenantId tenantId,
        long telegramChatId,
        TelegramAnnouncementTemplateKey templateKey,
        IReadOnlyDictionary<string, string>? parameters,
        CancellationToken cancellationToken);
}
