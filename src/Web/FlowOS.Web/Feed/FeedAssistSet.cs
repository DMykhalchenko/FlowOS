// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// The assist content for a (role, feed group, context) triple: a barrel of cards. Assist cards carry
// their own context/goal text (component-canon §6a) — there is no separate headline block. An
// optional refine InlineLink accompanies the barrel (e.g. «Змінити дисципліни» on the student feed).
public sealed record FeedAssistSet(
    IReadOnlyList<FeedAssistCard> Cards,
    FeedAssistLink? InlineLink = null);
