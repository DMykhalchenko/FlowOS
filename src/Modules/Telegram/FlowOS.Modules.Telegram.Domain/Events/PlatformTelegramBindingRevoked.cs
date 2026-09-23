// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Telegram.Domain.Events;

// #5975 / DEC-136 §6 / DEC-137 §7 — an OPERATOR revoked this binding (action B, "Відкликати
// Telegram-привʼязку"), distinct from the person's own disconnect and from the automatic
// supersede-on-reactivation in PlatformTelegramVerificationHandler (neither of which carries an operator or
// a reason, and neither raises this event). The operator audit trail lives in the Platform module, which
// this module may not reference directly (Architecture Rules) — so this event is the only way the change
// reaches it, via the Web-layer OperatorAuditBridgeHandler (ADR-0022 §1).
public sealed record PlatformTelegramBindingRevoked(
    PlatformActorId ActorId,
    long TelegramUserId,
    string Reason,
    PlatformActorId OperatorId,
    DateTimeOffset OccurredAtUtc);
