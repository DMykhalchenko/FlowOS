// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Taxonomy;

/// <summary>
/// The bound on how many disciplines a PERSON may have selected at once for their own role —
/// shared by <c>PractitionerProfile</c> (Practitioner module) and <c>StudentProfile</c> (Relationships
/// module), which sit in sibling modules that must not reference each other (FlowOS#5318, mirrors
/// <see cref="Platform.ProfileDisplayName"/>'s reasoning for the same cross-module-constant problem).
///
/// Scoped to PERSONAL selection only. A studio's welcomed-discipline taxonomy
/// (<c>AdminDisciplinesSettingsBody</c> / <c>StudioSettingsBody</c>) is what the studio OFFERS, not
/// what one person does — a large studio legitimately teaches more than this many disciplines, so
/// that surface does not reference this constant.
/// </summary>
public static class DisciplineSelectionLimit
{
    /// <summary>
    /// Owner starting point (#5318): a practitioner profile with ~40 disciplines turned the kicker
    /// above the display name into a wall of text that pushed the name off the card.
    /// </summary>
    public const int Max = 10;
}
