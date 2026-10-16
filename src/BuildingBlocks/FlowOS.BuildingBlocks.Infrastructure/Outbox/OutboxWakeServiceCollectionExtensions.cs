// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

public static class OutboxWakeServiceCollectionExtensions
{
    // The wake signal the drain worker takes, and the listener that raises it from PostgreSQL's NOTIFY. If the listener is
    // down the signal is simply never raised and the drain runs on its interval, as before #7839.
    //
    // The connection string is resolved when the listener is BUILT, not when it is registered: a host whose configuration is
    // completed after registration (a test host that points the app at its own database) would otherwise listen on the wrong
    // one, and nothing would say so — the drain would simply never wake.
    public static IServiceCollection AddOutboxWake(this IServiceCollection services, Func<IServiceProvider, string> connectionString)
    {
        services.TryAddSingleton<OutboxWake>();
        services.AddSingleton<IHostedService>(sp => new OutboxNotifyListener(
            connectionString(sp),
            sp.GetRequiredService<OutboxWake>(),
            sp.GetRequiredService<ILogger<OutboxNotifyListener>>()));
        return services;
    }
}
