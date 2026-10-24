// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One round section button of PublicHero (D13-P3): where it jumps, what it is called, its glyph, and the
// optional count shown as the badge. In the row layout (D19-S2) the tile shows the count, or `Glyph` — a short
// mark such as the italic «i» of «Умови» — where the section has no count; the icon is the fan's alone.
public sealed record PublicHeroSection(string Href, string Label, string Icon, int? Count = null, string? Glyph = null);
