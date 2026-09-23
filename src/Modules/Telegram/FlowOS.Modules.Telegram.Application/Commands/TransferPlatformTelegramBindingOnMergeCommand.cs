// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application.Commands;

// #5975, action A / DEC-137 §4. The retired account's active binding (if any) is revoked, then the survivor
// takes it — DEC-132's one-phone-key-one-active-binding invariant satisfied throughout, never bypassed. A
// pair with no active binding on the retired side is a no-op, not a refusal: not every merged pair has a
// Telegram binding to move.
public sealed record TransferPlatformTelegramBindingOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
