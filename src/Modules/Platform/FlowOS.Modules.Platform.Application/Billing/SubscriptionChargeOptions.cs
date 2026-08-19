// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Platform.Application.Billing;

// The billing charge parameters the scheduler needs to form a token charge (#3180f) — the monthly Pro price
// (owner ruling: 500 UAH), the description shown to the payer, and the server callback URL LiqPay POSTs the
// authoritative result to (the app's /platform/billing/callback, a deployment value). A plain injected
// record bound from config in Infrastructure, so the Application scheduler depends on values, not on
// IConfiguration or a per-tenant credential.
public sealed record SubscriptionChargeOptions(Money MonthlyPrice, string Description, string ServerCallbackUrl);
