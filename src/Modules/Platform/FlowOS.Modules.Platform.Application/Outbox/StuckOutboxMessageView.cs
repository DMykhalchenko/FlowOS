// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — one row of the stuck-outbox-events page. Deliberately carries no Payload field — see
// docs/ui/pages/platform/outbox/spec.md → "What is rendered — and what is not".
public readonly record struct StuckOutboxMessageView(
    Guid Id,
    string EventType,
    int Attempts,
    int MaxAttempts,
    DateTimeOffset OccurredAtUtc,
    string LastError,
    Guid? TenantId,
    Guid? SubjectId,
    IReadOnlyList<string> Subscribers);
