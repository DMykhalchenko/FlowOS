// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// The ink of a direction word. Colour is a third cue behind the word itself and never the only one (§5a).
internal static class TrustFeedTone
{
    public static FeedStatusTone Of(TrustDirection direction) => direction switch
    {
        TrustDirection.Strengthened => FeedStatusTone.Positive,
        TrustDirection.Weakened => FeedStatusTone.Warning,
        _ => FeedStatusTone.Neutral,
    };
}
