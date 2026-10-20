// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// What a space says is near it (D16-S3 «Поруч», DEC-229 item 2). The shelter is not here: it is an amenity with its walking minutes
// and the alarm rule (DEC-359), and a second statement of it would be two answers to one question. Persisted by NAME in the stored
// shape, so reordering is safe; a new value goes at the end.
public enum PlaceNearbyKind
{
    Metro = 1,
    Parking = 2,
}
