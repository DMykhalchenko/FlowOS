// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// A single barrel card — a tonal action plane (no box). Strings are localization keys resolved by
// the rendering component (mirrors FeedGroup.LabelKey), so the provider stays pure and testable.
// NavigateTo is a concrete route — navigation is always toward a named destination (TRC-IA-NAV-001).
public sealed record FeedAssistCard(
    string Icon,
    string ContextKey,
    string TitleKey,
    string DetailKey,
    string NavigateTo);
