// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// A presentational feed-group tab for FlowFeedGroupBar — identity + label + optional count, plus the
// section it sits in when the ring is two-level (§6a-group, #4800; null = a top-ring cell in its own
// right, which is both the anchor's case and every cell's case on a short ring).
// Deliberately decoupled from the Feed-layer FeedGroup model (the page maps one to the other).
public sealed record FlowFeedTab(string Id, string Label, int? Count = null, FlowRingSection? Section = null);
