// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One tab of PublicDeskFrame (D36-S1): where it leads, its name, the optional count beside it, and whether it is the open one.
// A tab is a link — the tab is a place in the URL, so the page works before any circuit and a tab can be shared.
public sealed record PublicDeskTab(string Href, string Label, int? Count = null, bool Selected = false);
