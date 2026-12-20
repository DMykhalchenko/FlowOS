// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// TS-001 §4.2 — the only branch OptionPicker's own C# makes. Auto (the default) resolves from
// Options.Count against InlineLimit; a caller may force one explicitly to skip that resolution.
public enum PickerMode
{
    Auto,
    Static,
    Inline,
    Sheet,
}
