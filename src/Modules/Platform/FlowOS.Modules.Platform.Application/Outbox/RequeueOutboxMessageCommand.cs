// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — Admin only (DEC-138), enforced at the caller (FlowOS.Web.Platform.PlatformOutboxAdminClient),
// same shape as every other operator command on this module. No reason field — see
// docs/ui/pages/platform/outbox/spec.md → "Requeue confirmation" for why DEC-141's reason requirement
// does not transfer to a requeue.
public sealed record RequeueOutboxMessageCommand(OperatorContext Operator, Guid MessageId);
