namespace FlowOS.Web.Feed;

// The single source of assist mapping for the feed. FeedPage holds no role→assist logic of its own
// (enforced by FeedAssistRoutingGuardTests); it asks the provider for every empty and end-of-feed
// slot. Returns null for any (role, group, context) combination that has no assist.
public interface IFeedAssistProvider
{
    FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context);
}
