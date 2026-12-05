// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #12203 — what the Telegram dispatch worker needs to deliver through the PLATFORM bot when the person has no studio binding:
/// their own platform binding, the bot, and the same templates a studio bot renders.
/// </summary>
internal sealed record PlatformTelegramRoute(
    IPlatformTelegramBindingRepository Bindings,
    IPlatformTelegramBotSender Bot,
    ITelegramMessageTemplateResolver Templates);
