// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// DEC-281 item 2 — the version of the wording of «Новини простору» a person sees next to the switch («нові заняття й зміни розкладу»). Raised when that wording changes, so a stored consent says
// which text it was given to.
public static class MarketingConsentWording
{
    public const int CurrentVersion = 1;
}
