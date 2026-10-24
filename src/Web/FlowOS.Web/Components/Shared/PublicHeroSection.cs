// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One round section button of PublicHero (D13-P3): where it jumps, what it is called, its glyph, and the
// optional count shown as the badge.
public sealed record PublicHeroSection(string Href, string Label, string Icon, int? Count = null);
