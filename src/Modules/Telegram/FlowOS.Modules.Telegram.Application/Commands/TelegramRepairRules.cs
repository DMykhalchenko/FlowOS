// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application.Commands;

public static class TelegramRepairRules
{
    // Each module keeps its own copy of this constant rather than referencing another module's
    // (AGENTS.md → Architecture Rules) — see AccountControlRules.MinReasonLength in Platform for the
    // sibling copy this one deliberately duplicates rather than depends on.
    public const int MinReasonLength = 10;
}
