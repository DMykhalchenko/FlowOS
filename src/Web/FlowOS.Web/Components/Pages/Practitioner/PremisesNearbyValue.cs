// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Practitioner;

// #7359 (D16-S3, slice 4c) — one «Поруч» answer the wizard holds until «Створити»: a distance in metres. The bound is the domain's (`PlaceNearby`), asked again when it is
// saved; the sheet only refuses what it can see. (A place word is not an input any more: the shelter that took one is entered once, on step 4 — DEC-371.)
public sealed record PremisesNearbyValue(int Metres);
