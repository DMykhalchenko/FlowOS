// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Telegram.Application.Commands;

// #5975, DEC-136/DEC-137 action B — "Відкликати Telegram-привʼязку". Independent of the merge action (A):
// this removes one door, never an account, and needs none of the merge's orchestration.
public sealed record RevokePlatformTelegramBindingByOperatorCommand(
    PlatformActorId Operator, Guid AccountId, string Reason);
