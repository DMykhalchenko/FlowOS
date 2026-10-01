// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Names the RECIPIENT by the shape of the sentence: who is being recommended to whom. Append-only, numbers written
// out — the persistence slice (#6776) decides whether it is stored by ordinal or by name, and this must be safe
// either way.
public enum RecommendationDirection
{
    // A studio is recommended TO a practitioner — the practitioner is told.
    StudioToPractitioner = 0,
    // A practitioner is recommended TO a studio — the studio's hosts are told.
    PractitionerToStudio = 1,
}
