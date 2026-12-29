// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>The real <c>HybridCache</c>, as the host registers it, for the clients that read through it (#11840).</summary>
internal static class PublicReadCacheHost
{
    public static ServiceProvider Create()
    {
        var services = new ServiceCollection();
        services.AddHybridCache();
        return services.BuildServiceProvider();
    }
}
