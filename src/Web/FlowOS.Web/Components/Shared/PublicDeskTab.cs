// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One tab of PublicDeskFrame (D36-S1): where it leads, its name, and whether it is the open one. No count beside the name (owner 19.11, #10975).
// A tab is a link — the tab is a place in the URL, so the page works before any circuit and a tab can be shared.
public sealed record PublicDeskTab(string Href, string Label, bool Selected = false);
