// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// A feed group as the policy describes it — identity + label key + whether it offers «Створити».
// The store binds a loader to produce the runnable FeedGroup.
//
// SubViews (§6a-subview, #6263 Principle B): a cell whose rows split into views switched on the plate,
// default first. Each sub-view carries the PARENT's Id and its own ViewId + Role, so the store binds it
// exactly like a cell and the page reuses every per-role branch unchanged. Empty for an ordinary cell.
public sealed record FeedGroupDescriptor(
    string Id,
    string LabelKey,
    bool AllowsCreate,
    FeedRole Role,
    string? ViewId = null,
    IReadOnlyList<FeedGroupDescriptor>? SubViews = null);
