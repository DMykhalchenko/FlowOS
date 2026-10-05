// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.BuildingBlocks.Infrastructure.Releases;

public static class ReleaseFlagsServiceCollectionExtensions
{
    /// <summary>Registers the release-flag read path (<see cref="IReleaseFlagGate"/>). Stateless over the
    /// live <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>, so it is a singleton.</summary>
    public static IServiceCollection AddReleaseFlags(this IServiceCollection services)
    {
        services.AddSingleton<IReleaseFlagGate, ReleaseFlagGate>();
        return services;
    }
}
