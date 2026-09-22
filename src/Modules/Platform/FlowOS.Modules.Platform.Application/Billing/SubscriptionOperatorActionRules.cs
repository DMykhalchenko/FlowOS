// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

public static class SubscriptionOperatorActionRules
{
    // The floor every operator action's reason meets on this page (subscriptions/spec.md → Operator
    // actions), same value as AccountControlRules and every other reason field in the platform backoffice.
    public const int MinReasonLength = 10;
}
