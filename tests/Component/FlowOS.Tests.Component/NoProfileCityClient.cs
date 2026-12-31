// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Geo;

namespace FlowOS.Tests.Component;

// The default of every component test: a viewer with no profile city. A test that cares replaces the registration.
internal sealed class NoProfileCityClient : IViewerProfileCityClient
{
    public Task<string?> GetOwnCityAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public Task<string?> GetCityAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}
