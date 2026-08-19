// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// A feed group as the policy describes it — identity + label key + whether it offers «Створити».
// The store binds a loader to produce the runnable FeedGroup.
public sealed record FeedGroupDescriptor(string Id, string LabelKey, bool AllowsCreate, FeedRole Role);
