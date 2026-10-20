// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Web.Components.Pages.Practitioner;

// #7359 (D16-S3, slice 4c) — one «Поруч» answer the wizard holds until «Створити»: a distance in metres OR a place word, never both. The bounds are the domain's
// (`PlaceNearby`), asked again when it is saved; the sheet only refuses what it can see.
public sealed record PremisesNearbyValue(int? Metres, PlaceNearbyPlace? Place);
