// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — Admin only (DEC-138), enforced at the caller (FlowOS.Web.Platform.PlatformOutboxAdminClient),
// same shape as every other operator command on this module. The reason is mandatory (DEC-306, D34-F4):
// it supersedes the earlier «no reason on a requeue» note in docs/ui/pages/platform/outbox/spec.md.
public sealed record RequeueOutboxMessageCommand(OperatorContext Operator, Guid MessageId, string Reason);
