// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #5985/DEC-140 — the operator lifecycle actions on a subscription. Every one carries the operator
// (audited) and a reason (required, SubscriptionOperatorActionRules.MinReasonLength) — DEC-140 gives every
// action here a reason, unlike AccountControlCommands' two exceptions.
public sealed record ExtendSubscriptionTrialCommand(OperatorContext Operator, SubscriptionSubject Subject, int Days, string Reason);
// DEC-320 — the one «відстрочка» of a case of non-payment, 1-7 days, with a reason.
public sealed record GrantSubscriptionGraceCommand(OperatorContext Operator, SubscriptionSubject Subject, int Days, string Reason);
public sealed record RetrySubscriptionChargeCommand(OperatorContext Operator, SubscriptionSubject Subject, string Reason);
public sealed record StopSubscriptionDunningCommand(OperatorContext Operator, SubscriptionSubject Subject, string Reason);
public sealed record RestartSubscriptionDunningCommand(OperatorContext Operator, SubscriptionSubject Subject, string Reason);

// The reason must cite the subject's own written request (DEC-140: "only on the subject's own written
// request"); the domain cannot verify that itself, so the field's own label carries the requirement
// (below, *Web*) and this command stores whatever the operator typed, same as every other reason here.
public sealed record CancelSubscriptionByOperatorCommand(OperatorContext Operator, SubscriptionSubject Subject, string Reason);
