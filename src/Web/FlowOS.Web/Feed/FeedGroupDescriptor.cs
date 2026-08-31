// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// A feed group as the policy describes it — identity + label key + whether it offers «Створити».
// The store binds a loader to produce the runnable FeedGroup.
//
// SectionId is the ring's two-level arrangement (§6a-group, #4800), stamped by FeedGroupPolicy.Resolve
// and null whenever the resolved ring is short enough to stay flat. It is a fact about the RING, not
// about the group — nothing downstream of the ring adapter reads it, and no Feed-module concept has a
// section. Null therefore means "this cell sits on the top ring as itself", which is both the anchor's
// case and every cell's case on a student's three-cell ring.
public sealed record FeedGroupDescriptor(
    string Id,
    string LabelKey,
    bool AllowsCreate,
    FeedRole Role,
    string? SectionId = null);
