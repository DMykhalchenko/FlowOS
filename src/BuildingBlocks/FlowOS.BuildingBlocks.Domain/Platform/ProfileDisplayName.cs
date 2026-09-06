// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// The bound on the name a person is known by, shared by every aggregate that stores one
/// (StudentProfile, PractitionerProfile) and by the EF configuration that maps the column.
///
/// The number lives here because the two aggregates sit in sibling modules that must not reference
/// each other, and because #5217 found it written out in four independent places that agreed with
/// each other and with nothing else: a widened or narrowed <c>display_name</c> column would have been
/// noticed by none of them. Every door — the register form, the phone interstitial, the settings
/// field, an external provider's name claim — passes through an aggregate, so the aggregate is where
/// the bound is ENFORCED; a check at a door is a courtesy that saves a round trip, never the guard.
/// </summary>
public static class ProfileDisplayName
{
    /// <summary>
    /// Matches <c>display_name character varying(200)</c>
    /// (Relationships <c>20260616140142_InitRelationshipsSchema</c>, Practitioner's own schema).
    /// Changing it means a migration on both columns in the same change.
    /// </summary>
    public const int MaxLength = 200;
}
