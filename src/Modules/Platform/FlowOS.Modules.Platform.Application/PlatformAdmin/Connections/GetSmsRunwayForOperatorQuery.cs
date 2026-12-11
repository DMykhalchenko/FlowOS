// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <param name="PricePerMessage">The price of one SMS in hryvnias, from the host's configuration; null when nobody wrote one.</param>
public sealed record GetSmsRunwayForOperatorQuery(OperatorContext Operator, DateTimeOffset NowUtc, decimal? PricePerMessage);
