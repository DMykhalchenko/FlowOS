// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Names the RECIPIENT by the shape of the sentence: who is being recommended to whom. Stored by NAME
// (#6776), so reordering is harmless there — but append-only with the numbers written out still holds, because the
// number is what any ordinal reader would see.
public enum RecommendationDirection
{
    // A studio is recommended TO a practitioner — the practitioner is told.
    StudioToPractitioner = 0,
    // A practitioner is recommended TO a studio — the studio's hosts are told.
    PractitionerToStudio = 1,
}
