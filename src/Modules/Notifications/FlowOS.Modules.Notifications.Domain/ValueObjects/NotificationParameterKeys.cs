// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

/// <summary>
/// Parameter keys this module gives a meaning of its own, as opposed to the free-form template data a
/// caller may put in the same bag (#3890).
/// </summary>
public static class NotificationParameterKeys
{
    /// <summary>
    /// The address to deliver to, captured when the notification was REQUESTED rather than resolved from
    /// the recipient's account when it is sent (#3915).
    /// </summary>
    /// <remarks>
    /// Only a caller whose recipient may cease to exist between those two moments should set it — today
    /// that is exactly one: the confirmation that an account deletion was carried out, where the account
    /// the address would otherwise be read from is the thing that was deleted. It is scrubbed from the
    /// row the moment delivery is over (<see cref="Entities.NotificationRequest.ForgetRecipientAddress"/>),
    /// so the copy lives for the delivery window and no longer.
    /// </remarks>
    public const string RecipientAddress = "RecipientAddress";

    /// <summary>
    /// Where the recipient sees the thing this notification is about — an app-relative route, decided by
    /// the DISPATCHING handler and carried on the row (#4139).
    /// </summary>
    /// <remarks>
    /// <para>Set only by a caller whose destination depends on something the template key cannot express.
    /// Today that is the booking trio addressed to a studio (booking.host_notified / host_cancelled /
    /// host_seat_released): BookingHostRecipientResolver sends each to EITHER the slot's linked instructor
    /// — actor-scoped, and possibly in a different tenant — OR the tenant's own Host account, and the two
    /// have no common surface. The key is identical in both cases, so a resolver reading it alone can only
    /// answer null (#4132) or answer wrongly. The handler that picked the recipient is the last place that
    /// knows, so it writes the answer down instead of leaving it to be re-derived.</para>
    ///
    /// <para>Every other key stays out of here for the same reason RecipientAddress is in: this is not
    /// template data. It is never substituted into a message — Email/Messenger/Telegram all substitute
    /// from their own per-template required-key list — and, unlike the address, it is never scrubbed: the
    /// in-app card is opened long after delivery is over, and an EmailLetter CTA (#4123/#4124) has no
    /// viewer to ask.</para>
    /// </remarks>
    public const string TargetRoute = "TargetRoute";

    /// <summary>
    /// DEC-366 / D42-K-E2 — the notification is sent in the name of the TEACHER of a class that has no studio, so the From display name reads
    /// «{teacher} через FlowOS» instead of the platform's. <see cref="SenderIsTeacher"/> is the marker ("1"); <see cref="SenderName"/> is the teacher's
    /// name when one was found and is absent otherwise, in which case the sender falls back to «Ваш викладач». The address is always the platform's.
    /// </summary>
    public const string SenderIsTeacher = "SenderIsTeacher";

    /// <summary>See <see cref="SenderIsTeacher"/>.</summary>
    public const string SenderName = "SenderName";

    /// <summary>
    /// #8685 - the CRM client a notification addressed to somebody ELSE (the host) is about, set by the handlers that put that client's name
    /// into <c>Name</c>. It is what lets the erasure of the client (<c>ClientDataErased</c>) find those rows: the recipient is the host, so a
    /// scan by recipient never reaches them. Rows written before this key existed carry none and age out with the retention sweep.
    /// </summary>
    public const string SubjectClientId = "SubjectClientId";

    /// <summary>
    /// DEC-265 (D22-R4) — set on a request that is the FALLBACK of another channel's request for the same matter (same recipient, same correlation key);
    /// the value is that channel's name. The fallback is sent only if the first one was not delivered: a delivered push suppresses the Telegram
    /// duplicate. Not template data, never substituted into a message.
    /// </summary>
    public const string FallbackOf = "FallbackOf";

    /// <summary>#7454 / DEC-264 D22-P4 — the Web-Push <c>tag</c>: the <c>ActionItemId</c> a handler carries, so a newer push about the SAME action
    /// REPLACES the old one on the device and the service worker can close it once the action is resolved. Absent, the payload tags by the
    /// notification's correlation key, which already identifies one fact.</summary>
    public const string ActionItemTag = "ActionItemTag";

    /// <summary>
    /// The title and the line a WEB PUSH shows when the dispatching handler composed them itself (D52-X30, #11384): for a message the sender and the start of the text. Only a push reads them;
    /// they are never substituted into a template, an e-mail or a card. Absent, the push says what its template says.
    /// </summary>
    public const string PushTitle = "PushTitle";

    /// <summary>The line of a web push; see <see cref="PushTitle"/>.</summary>
    public const string PushBody = "PushBody";
}
