namespace FlowOS.Web.Components.Shared;

// One cell of a FlowRing (component-canon §4a/§6a). Identity + label, plus the optional extras the
// two ring surfaces layer on top of the shared geometry: a Count badge on the active cell (feed),
// a Filled ✓ marker on the active cell, and a Locked sibling that shows the lock glyph and is inert.
public sealed record FlowRingItem(
    string Id,
    string Label,
    int? Count = null,
    bool Filled = false,
    bool Locked = false);
