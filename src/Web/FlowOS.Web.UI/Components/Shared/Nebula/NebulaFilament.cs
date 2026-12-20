// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared.Nebula;

// #4016 — one filament path of the avatar nebula, already formatted for the SVG attribute it lands in.
// The strings are produced once by the Random walk and reused from cache, so the invariant-culture
// formatting is paid on the miss, not on every render.
public sealed record NebulaFilament(string D, string Colour, string W, string O);
