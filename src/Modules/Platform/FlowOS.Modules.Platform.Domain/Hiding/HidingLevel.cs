// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Hiding;

// DEC-139 §2 — how far a person is hidden from the platform's public surfaces. Carried by
// SubjectHidingChanged and stored by every consumer's projection, so the numbers are a contract: a level is
// written out explicitly and a new one goes at the END, never between two existing ones.
public enum HidingLevel
{
    None = 0,

    // CatalogueHide: gone from discover, search and the sitemap; the direct link keeps working (DEC-139 §4).
    Catalogue = 1,

    // AccountLock: gone from feed, schedule and discover.
    Everywhere = 2,
}
