// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

public sealed record TelegramUpdate(
    long UpdateId,
    string UpdateType,
    string? MessageText,
    long? FromUserId,
    long? ChatId,
    string? CallbackQueryId,
    string? CallbackData,
    // #4513 — a phone number shared via WebApp.requestContact() arrives HERE, as an ordinary message on
    // this bot's webhook — never back to the Mini App's own JS (Telegram's platform docs are explicit:
    // "The phone number itself does not return to the JavaScript callback. It only comes back to the bot
    // as a server-side update"). ContactUserId is the Telegram user id the shared contact BELONGS TO,
    // which is not necessarily the sender (Telegram lets a person forward someone else's contact card) —
    // a handler must compare it against FromUserId before trusting the phone as "this sender's own".
    string? ContactPhoneNumber = null,
    long? ContactUserId = null,
    // #4503 — a private notification chat must be bound only from a chat that belongs to exactly the
    // bound person. Telegram's own values: "Private" (the only one that qualifies), "Group",
    // "Supergroup", "Channel". Null for update types with no chat at all (e.g. a bare CallbackQuery
    // carries its own message's chat separately and is out of scope here).
    string? ChatType = null,
    // #4527 — a studio's announcement channel is a GROUP, and TelegramAnnouncementChannel.Register wants
    // its title. Telegram's message.chat.title for a Group/Supergroup; null for a Private chat (which has
    // no title) or when the webhook mapper (Infrastructure, T3) has not populated it yet.
    string? ChatTitle = null);
