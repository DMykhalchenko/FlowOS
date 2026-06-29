namespace FlowOS.Web.Feed;

// The assist content for a (role, feed group, context) triple: a message block above and a barrel
// of cards below. SubHeadlineKey may contain a "{disciplines}" token the component interpolates.
public sealed record FeedAssistSet(
    string HeadlineKey,
    string? SubHeadlineKey,
    IReadOnlyList<FeedAssistCard> Cards,
    FeedAssistLink? InlineLink = null);
