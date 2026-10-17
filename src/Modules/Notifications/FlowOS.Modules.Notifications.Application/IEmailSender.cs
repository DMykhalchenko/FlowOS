// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application;

// #1967 — THE CHANNEL THAT WAS DECLARED AND NEVER BUILT.
//
// `NotificationChannel.Email` has existed as an enum value since the beginning. Nothing implemented it: no
// sender, no abstraction, zero hits in the codebase. So every notification the product ever requested on
// Email was written to the queue, retried, and delivered to nobody — including `collaboration.invited`, the
// ONLY notification ever addressed to a teacher (#2659).
//
// It matters more than "one more channel". Telegram delivery refuses any recipient that is not a
// `client:<guid>` — a teacher is not a client of the studio, so Telegram cannot reach them at all (#2671).
// Email accepts a person's own address. So this is the first channel that can reach a practitioner, and
// until it exists a teacher and a host cannot be notified BY ANYTHING.
public interface IEmailSender
{
    /// Sends one message. Returns false for a failure the caller should RETRY (the server was unreachable,
    /// the mailbox was busy); throws for a permanent one (the address is not an address). The distinction is
    /// the dispatcher's whole job — a retry on a permanently-bad address is a loop that never ends.
    Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken);

    /// False when no SMTP host is configured. The dispatcher then does NOT drain the queue — it leaves the
    /// notifications pending rather than marking them failed, because "we cannot send yet" is not the same
    /// as "this could not be sent", and burning the retry count on a missing config would discard real
    /// messages the moment the config arrives.
    bool IsConfigured { get; }
}

/// `Body` is the plain-text rendering and is never optional: it is what a client that cannot — or will not —
/// render HTML actually shows, so an HTML-only message is a message some recipients receive blank. When
/// `HtmlBody` is present the two are sent as alternatives of the SAME message (multipart/alternative), not as
/// two messages; they must therefore say the same thing.
///
/// `ReplyTo` is where an answer to this message lands. It is OPTIONAL and null means no header at all, never
/// a fabricated one: the configured From is `no-reply@`, so a letter that asks to be answered without this
/// header points the reader at a mailbox nobody reads (#4142). Only a letter whose copy actually asks for a
/// reply sets it — the two land together or neither does.
public sealed record EmailMessage(
    string To, string Subject, string Body, string? HtmlBody = null, string? ReplyTo = null,
    // DEC-366 / D42-K-E2 — the From DISPLAY name, when a message is sent in someone's name («{teacher} через FlowOS»). Null keeps the platform's
    // configured name. Never the address: that stays the platform's no-reply, so no sender identity is needed.
    string? FromName = null);
