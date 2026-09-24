// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Application.Commands;

public sealed record MoveClientLinksOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);
