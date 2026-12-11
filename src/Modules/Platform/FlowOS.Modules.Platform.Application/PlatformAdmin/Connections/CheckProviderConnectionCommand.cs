// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

public sealed record CheckProviderConnectionCommand(OperatorContext Operator, ConnectionCheckTarget Target);
