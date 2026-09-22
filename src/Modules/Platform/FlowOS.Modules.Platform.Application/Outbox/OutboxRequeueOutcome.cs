// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — the result of attempting to stage a requeue, before the audit entry and the save.
public enum OutboxRequeueOutcome
{
    Staged,
    NotFound,
    NotStuck,
    UnsafeSubscriber,
}
