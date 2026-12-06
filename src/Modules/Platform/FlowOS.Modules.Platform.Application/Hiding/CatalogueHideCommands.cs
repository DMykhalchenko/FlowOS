// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.Hiding;

// #6043 / DEC-139 — the operator's catalogue hide. Both carry the operator (audited) and a reason (required).
public sealed record HideFromCatalogueCommand(OperatorContext Operator, Guid ActorId, string Reason, string DisplayReason);
public sealed record ClearCatalogueHideCommand(OperatorContext Operator, Guid ActorId, string Reason);
