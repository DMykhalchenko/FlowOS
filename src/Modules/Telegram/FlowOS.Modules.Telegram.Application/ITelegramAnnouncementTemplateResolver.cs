// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application;

// #4528 — a sibling to ITelegramMessageTemplateResolver, deliberately NOT a reuse of it. That resolver's
// whole catalogue (TelegramTemplateKeys) is person-notification text addressed to whoever holds a
// TelegramIdentityBinding; keying it by a closed announcement-only enum instead of adding string
// constants to the person-shaped catalogue keeps a studio's group announcements from being one typo away
// from resolving a person's private template, or vice versa.
public interface ITelegramAnnouncementTemplateResolver
{
    string Resolve(
        TelegramAnnouncementTemplateKey templateKey,
        string locale,
        IReadOnlyDictionary<string, string>? parameters = null);
}
