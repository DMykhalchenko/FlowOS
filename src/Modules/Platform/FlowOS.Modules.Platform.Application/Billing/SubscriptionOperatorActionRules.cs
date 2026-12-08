// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

public static class SubscriptionOperatorActionRules
{
    // The floor every operator action's reason meets on this page (subscriptions/spec.md → Operator
    // actions), same value as AccountControlRules and every other reason field in the platform backoffice.
    public const int MinReasonLength = 10;

    // #12379 — how long a charge goes unanswered before the operator may record its outcome by hand; until then the
    // webhook and the status sweep are still expected to.
    public static readonly TimeSpan UnansweredChargeAfter = TimeSpan.FromHours(24);

    public static bool IsChargeUnanswered(DateTimeOffset? initiatedAt, DateTimeOffset now)
        => initiatedAt <= now - UnansweredChargeAfter;

    // One reading of «a reason was given» for every operator action on a subscription (DEC-306).
    public static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (trimmed is null || trimmed.Length < MinReasonLength)
            throw new InvalidOperationException("platform.subscription.reason_required");
        return trimmed;
    }
}
