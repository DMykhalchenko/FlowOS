// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Domain.ValueObjects;

public readonly record struct TelegramAnnouncementChannelId(Guid Value)
{
    public static TelegramAnnouncementChannelId New() => new(Guid.NewGuid());
}
