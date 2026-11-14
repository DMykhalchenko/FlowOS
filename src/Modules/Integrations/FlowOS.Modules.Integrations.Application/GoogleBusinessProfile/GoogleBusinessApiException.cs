// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;

// #10258 (G4) — a Business Profile API refusal with the provider status as a field, so a caller can treat an expired
// token (recoverable by one refresh) differently from the rest. Derives from InvalidOperationException like
// GoogleCalendarApiException, so a caller that does not care about the status catches the one type.
public sealed class GoogleBusinessApiException : InvalidOperationException
{
    public const int UnknownStatus = 0;

    public GoogleBusinessApiException(int statusCode, string? responseBody)
        : base($"integration.google_business_request_failed: {statusCode} {responseBody}") => StatusCode = statusCode;

    public GoogleBusinessApiException()
        : base("integration.google_business_request_failed") => StatusCode = UnknownStatus;

    public GoogleBusinessApiException(string? message) : base(message) => StatusCode = UnknownStatus;

    public GoogleBusinessApiException(string? message, Exception? innerException) : base(message, innerException) => StatusCode = UnknownStatus;

    public int StatusCode { get; }

    public bool IsUnauthorized => StatusCode == 401;
}
