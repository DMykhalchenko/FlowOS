// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// Where an assist set is rendered: the empty-feed barrel, or the inline slot at the tail of a
// non-empty feed. Empty shows the full barrel; EndOfFeed shows exactly one focused card.
// Component-canon §6a: "Empty feed → a suggested action (assist), never a blank state."
public enum FeedAssistContext
{
    Empty,
    EndOfFeed,
}
