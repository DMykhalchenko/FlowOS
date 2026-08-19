// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The single source of assist mapping for the feed. FeedPage holds no role→assist logic of its own
// (enforced by FeedAssistRoutingGuardTests); it asks the provider for every empty and end-of-feed
// slot. Returns null for any (role, group, context) combination that has no assist.
public interface IFeedAssistProvider
{
    // `reason` (#2781) refines an EMPTY assist by WHY the cell is empty — the provider maps it to the true
    // card (e.g. «Обране»: follows-nobody vs followed-but-quiet). Defaults to Unknown, which yields the
    // cell's single default card, so every un-migrated cell is unaffected.
    FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown);
}
