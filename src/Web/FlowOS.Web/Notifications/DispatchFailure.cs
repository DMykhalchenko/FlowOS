// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Web.Notifications;

// AUD-NOTI-019 (#8691) — what a dispatch worker records when a SENDER throws.
//
// Only MarkFailed advances RetryCount. A sender exception that no branch maps (an HttpRequestException, a timeout from an unreachable endpoint)
// used to escape to the tick-level catch, which logs and continues: the row stayed Requested, the due-query re-selected it on the next tick, and
// nothing ever moved RetryCount toward its ceiling. The workers now catch it at the send, record DeliveryFailed with the channel's own bounded
// willRetry, and so reach the ceiling like any other transient failure.
internal static class DispatchFailure
{
    private const int FailureCodeMaxLength = 128;

    /// <summary>
    /// A sender's deliberate, permanent refusal: an <see cref="InvalidOperationException"/> whose message is a dot-namespaced domain key
    /// (<c>notification.email_address_invalid</c>). Retrying one is a loop that never ends, so it is the only exception recorded with
    /// <c>willRetry: false</c>. Any other InvalidOperationException ("Sequence contains no elements") is a defect, not a verdict about the recipient.
    /// </summary>
    public static bool IsPermanentRefusal(Exception ex) =>
        ex is InvalidOperationException
        && ex.Message.Length <= FailureCodeMaxLength
        && DomainErrorLocalizer.IsDomainErrorCode(ex.Message);

    /// <summary>
    /// The text stored in the 128-character <c>FailureCode</c> column. An exception message is free text, so it is recorded only when it is a
    /// domain key; everything else collapses to one fixed code.
    /// </summary>
    public static string CodeOf(Exception ex) =>
        IsPermanentRefusal(ex) ? ex.Message : DomainErrorCodes.Notification.DeliveryFailed;
}
