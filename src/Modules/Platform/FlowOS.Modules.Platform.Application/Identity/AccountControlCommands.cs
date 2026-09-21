// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #5976 / DEC-141 — the operator's account controls. Every one carries the operator (audited) and a reason
// (required, AccountControlRules.MinReasonLength) — except the two the reason is not a message for.
public sealed record LockAccountCommand(OperatorContext Operator, Guid AccountId, AccountLockKind? Kind, string Reason);
public sealed record UnlockAccountCommand(OperatorContext Operator, Guid AccountId, string Reason);
public sealed record RevokeAllSessionsCommand(OperatorContext Operator, Guid AccountId, string Reason);
public sealed record MarkAccountInternalCommand(OperatorContext Operator, Guid AccountId, string Reason);
public sealed record ClearAccountInternalCommand(OperatorContext Operator, Guid AccountId, string Reason);
