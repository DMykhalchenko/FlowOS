// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// A single FlowSelect choice — one source for both the native <select> (touch) and the custom
// washi listbox (desktop). (#1981) Element is an optional five-elements taxonomy key (wood/fire/
// earth/metal/water, case-insensitive) that renders a leading colour dot before the label (§4a); null = no dot.
public sealed record FlowSelectOption(string Value, string Label, string? Element = null);
