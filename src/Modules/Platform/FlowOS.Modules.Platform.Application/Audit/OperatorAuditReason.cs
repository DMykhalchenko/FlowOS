// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

// DEC-306 / DEC-315 (#7560): every changing operator action carries a reason, and it goes to the audit. The handler asks for it BEFORE it changes
// anything, so a blank one leaves the subject as it was and writes no entry.
public static class OperatorAuditReason
{
    public const int MaxLength = 500;

    public static string Require(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new InvalidOperationException("platform.audit_reason_required");

        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }
}
