namespace FlowOS.Web.Components.Shared;

// A single FlowSelect choice — one source for both the native <select> (touch) and the custom
// washi listbox (desktop). (#1981)
public sealed record FlowSelectOption(string Value, string Label);
