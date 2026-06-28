namespace FlowOS.Web.Components.Shared;

// A category cell on the settings drum (page-canon §47-56): identity + label, whether it is already
// filled (✓) and whether it is locked behind the active hard gate.
public sealed record SettingsCategory(string Id, string Label, bool Filled = false, bool Locked = false);
