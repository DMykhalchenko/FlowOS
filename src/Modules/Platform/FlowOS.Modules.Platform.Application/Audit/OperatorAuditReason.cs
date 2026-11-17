// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

// DEC-306 / DEC-315 (#7560): every changing operator action carries a reason, and it goes to the audit. The handler asks for it BEFORE it changes
// anything, so a blank one leaves the subject as it was and writes no entry.
public static class OperatorAuditReason
{
    public const int MaxLength = 500;

    // An event written before DEC-306 can reach the bridge with an operator and no reason. The entry is still written, saying so, rather than
    // refused (the drain would retry it to its limit and the change would have no trail) or given a reason nobody typed.
    public const string NotCarriedByTheEvent = "reason not carried by the event (written before DEC-306)";

    public static string Require(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new InvalidOperationException("platform.audit_reason_required");

        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }
}
