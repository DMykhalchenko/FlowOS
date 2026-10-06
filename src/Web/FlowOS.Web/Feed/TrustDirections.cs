// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

public static class TrustDirections
{
    // Weakened is reachable only because every caller passes a SIGNED value (#4030): the floored balance
    // is the one public number, and clamping before this call made «Послабилась» structurally impossible.
    public static TrustDirection Of(decimal signedValue) =>
        signedValue > 0 ? TrustDirection.Strengthened
        : signedValue < 0 ? TrustDirection.Weakened
        : TrustDirection.Neutral;
}
