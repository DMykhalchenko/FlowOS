// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// A presentational feed-group tab for FlowFeedGroupBar — identity + label + optional count.
// Deliberately decoupled from the Feed-layer FeedGroup model (the page maps one to the other).
public sealed record FlowFeedTab(string Id, string Label, int? Count = null);
