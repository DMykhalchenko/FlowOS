// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Zoom;

public enum ZoomApiFailure
{
    // Zoom answered and said no (a 4xx other than the two below): nothing was created.
    Refused,
    // The token or the refresh token is not accepted: the person removed the app or revoked it.
    Unauthorized,
    // 429 — the host's daily or per-second limit.
    RateLimited,
    // A timeout, a dropped connection or a 5xx AFTER the request left: Zoom may or may not have acted.
    Unknown,
}
