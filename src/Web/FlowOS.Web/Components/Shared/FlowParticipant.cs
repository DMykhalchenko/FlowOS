namespace FlowOS.Web.Components.Shared;

/// <summary>
/// A participant row in the §4a Учасники section (учні/клієнти added during creation).
/// <paramref name="Element"/> is the discipline element (wood/fire/earth/metal/water) that tints the
/// avatar; empty falls back to a neutral tint.
/// </summary>
public sealed record FlowParticipant(string Id, string Name, string Detail, string Element = "");
