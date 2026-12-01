// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One round section key of PublicHero (D13-P3): where it jumps, what it is called, and its glyph. No count: the keys of /p and /s carry none (owner 19.11).
public sealed record PublicHeroSection(string Href, string Label, string Icon);
