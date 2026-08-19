// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The opaque LiqPay recurring-charge token FlowOS uses to drive each renewal itself (action:pay +
// recurringbytoken). NEVER the PAN — redacted ToString so an accidental interpolation or log can never
// leak it (mirrors Payments' ProviderToken, but a SEPARATE type: platform billing shares no token with
// the client→studio Payments context). Stored at-rest-encrypted; matched by a deterministic TokenHash.
public readonly record struct RecurringToken(string Value)
{
    public override string ToString() => "[REDACTED]";
}
