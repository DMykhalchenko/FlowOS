// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// A barrel card with its keys already resolved to display text — what FlowFeedAssist renders.
// FeedPage builds these from FeedAssistCard via its localizer.
public sealed record FeedAssistCardView(string Icon, string Context, string Title, string Href, string TitleKey = "");
