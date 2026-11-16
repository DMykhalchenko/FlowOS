// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// DEC-281 item 2 — the door «Новини простору» was switched on at. Persisted by number inside the consent, so append-only and written out.
public enum MarketingConsentChannel
{
    // The public booking page of a space, `/s`.
    PublicPage = 1,

    // The embeddable booking widget (DEC-298).
    Widget = 2,
}
