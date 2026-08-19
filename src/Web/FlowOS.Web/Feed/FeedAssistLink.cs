// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// An inline link inside the message text (e.g. student «Змінити дисципліни →»), distinct from the
// barrel cards: it edits context rather than being a destination action.
public sealed record FeedAssistLink(string TextKey, string NavigateTo);
