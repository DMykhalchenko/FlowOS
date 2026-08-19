// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// Webhook-reconciliation policy (#3211). AllowSandboxSuccess gates whether LiqPay's "sandbox" status counts
// as a success that ACTIVATES a real subscription. Off in production (a sandbox callback must never move a
// paid subscription); a non-prod environment sets it true to exercise the flow end-to-end. Defense in depth:
// prod never sends sandbox=1, but a stray sandbox callback should be inert rather than trusted.
public sealed record BillingReconcileOptions(bool AllowSandboxSuccess);
