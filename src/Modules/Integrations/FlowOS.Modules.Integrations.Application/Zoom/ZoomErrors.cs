// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Zoom;

// Dot-namespaced keys carried by InvalidOperationException, as the rest of the codebase does.
public static class ZoomErrors
{
    public const string NotConnected = "zoom.not_connected";
    public const string ConnectionRevoked = "zoom.connection_revoked";
    public const string MeetingRefused = "zoom.meeting_refused";
    public const string RateLimited = "zoom.rate_limited";
    public const string OutcomeUnknown = "zoom.outcome_unknown";
    public const string RequestInProgress = "zoom.request_in_progress";
    public const string AuthorizationRefused = "zoom.authorization_refused";
}
