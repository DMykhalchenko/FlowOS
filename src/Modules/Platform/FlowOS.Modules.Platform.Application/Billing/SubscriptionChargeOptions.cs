// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// The billing charge parameters common to every charge the scheduler/purchase path issues — the payer-
// facing description and the server callback URL LiqPay POSTs the authoritative result to (the app's
// /platform/billing/callback, a deployment value). The AMOUNT is never here: it is priced per BillingPeriod
// via SubscriptionPlanPricing.PriceFor, read at the call site from the subject's own subscription (#4531) —
// a single flat price here is exactly the bug that let a six-month purchase renew at the monthly rate.
public sealed record SubscriptionChargeOptions(string Description, string ServerCallbackUrl);
