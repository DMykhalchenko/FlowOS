// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

/// <summary>The person and the device behind a live access token. The person comes from the token alone — no request argument names one.</summary>
public sealed record FirstPartyCaller(PlatformActorId ActorId, Guid SessionId);
