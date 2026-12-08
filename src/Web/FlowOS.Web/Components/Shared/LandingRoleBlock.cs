// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One block of «Що відкривається» on a landing role screen (D35 W20-02…04, boards of 2026-10-24): a glyph, a title and one
// plain sentence or three. `Soon` is the board's «· незабаром» — a promise the product has not shipped is marked, never silent.
public sealed record LandingRoleBlock(string Title, string Text, string Icon, bool Soon = false, string? LinkText = null, string? LinkHref = null);
