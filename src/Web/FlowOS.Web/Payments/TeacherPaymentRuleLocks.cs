// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #11745 (boards TeacherPayRulesCashLocked, TeacherPayRulesOnSiteLocked) — a choice that would leave a student no way to pay is refused in words.
// The dead end is: cash off AND no terminal AND (no online provider OR the rule is «На місці»). The page cannot know the rule of the space behind
// «Як у просторі», so that case is not locked here.
internal static class TeacherPaymentRuleLocks
{
    // Switching cash OFF closes the dead end when she has no terminal and either no online provider or an «На місці» rule.
    internal static bool CashSwitchLocked(bool cashAccepted, bool hasTerminal, bool hasOnlineProvider, PaymentTimingPolicy? timing)
        => cashAccepted && !hasTerminal && (!hasOnlineProvider || timing == PaymentTimingPolicy.Off);

    // Choosing «На місці» closes it when cash is off and she has no terminal, whatever is connected online.
    internal static bool OnSiteChoiceLocked(bool cashAccepted, bool hasTerminal)
        => !cashAccepted && !hasTerminal;
}
