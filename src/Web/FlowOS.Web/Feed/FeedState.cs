// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The load lifecycle of a feed cell, as the page paints it. Extracted from FeedPage (where it was a
// private nested enum) so the load/empty/content render decision can be unit-tested through
// FeedDisplayPolicy without standing up the whole component (#3192).
internal enum FeedState
{
    Loading,
    Loaded,
    Error,
}
