// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// TRC-GOOGLE-CALENDAR-001 (#4570) — a Google Calendar API refusal, with the provider status as a FIELD.
//
// Before this the adapter threw a bare InvalidOperationException whose only record of the status was
// inside the message TEXT, so a caller that wants to treat a 401 differently from a 500 — per
// google-calendar-blueprint.md's "Google API 401 (token expired) | Attempt silent refresh; on failure ->
// Degraded" — had to string-sniff another module's error vocabulary from the Web layer.
//
// It derives from InvalidOperationException deliberately, not for convenience: every existing call site
// (both Pattern A tenant-calendar handlers and the practitioner push/pull paths) catches
// InvalidOperationException, so their behaviour is unchanged by construction rather than by inspection.
// A caller that wants the status opts in by catching this type first.
public sealed class GoogleCalendarApiException : InvalidOperationException
{
    // A status Google did not give us. The three constructors below exist because the BCL exception
    // convention (RCS1194) requires them, and they are the ONLY way to reach it — the adapter always has
    // a real status, so no code path in this repository produces UnknownStatus.
    public const int UnknownStatus = 0;

    public GoogleCalendarApiException(int statusCode, string? responseBody)
        : base($"{DomainErrorCodes.Integration.GoogleCalendarRequestFailed}: {statusCode} {responseBody}") =>
        StatusCode = statusCode;

    public GoogleCalendarApiException()
        : base(DomainErrorCodes.Integration.GoogleCalendarRequestFailed) => StatusCode = UnknownStatus;

    public GoogleCalendarApiException(string? message) : base(message) => StatusCode = UnknownStatus;

    public GoogleCalendarApiException(string? message, Exception? innerException)
        : base(message, innerException) => StatusCode = UnknownStatus;

    public int StatusCode { get; }

    // The one status this codebase branches on today: an expired or invalidated access token, which is
    // recoverable by exactly one refresh attempt. Named rather than compared to 401 at each call site.
    public bool IsUnauthorized => StatusCode == 401;
}
