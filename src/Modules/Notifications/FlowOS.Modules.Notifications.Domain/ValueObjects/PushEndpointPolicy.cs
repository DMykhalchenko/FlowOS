// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Net;

namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// The push name of the shared public-address policy (#8653): one definition for push endpoints and webhooks.
public static class PushEndpointPolicy
{
    public static bool IsAcceptableEndpoint(string? endpoint) => PublicEndpointPolicy.IsAcceptableEndpoint(endpoint);

    public static bool IsPublicAddress(IPAddress address) => PublicEndpointPolicy.IsPublicAddress(address);
}
