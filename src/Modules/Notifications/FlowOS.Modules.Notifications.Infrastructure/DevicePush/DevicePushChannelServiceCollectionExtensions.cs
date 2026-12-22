// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Notifications.Infrastructure.DevicePush;

// Registers the native-shell push transport (net11 3.7, #11872), the AddWebPushChannel pattern. With no FCM settings the gateway reports «not configured» and the sender
// sends nothing, so a host without the owner's key behaves exactly as before.
public static class DevicePushChannelServiceCollectionExtensions
{
    public static IServiceCollection AddDevicePushChannel(this IServiceCollection services)
    {
        services.AddOptions<FcmOptions>().BindConfiguration(FcmOptions.SectionName);
        // One instance for the process: the gateway keeps the OAuth access token it fetched, so a new instance per call would ask Google for one every time. Redirects are off
        // (the two hosts are fixed) and the connection lives five minutes so a changed address is picked up.
        services.AddSingleton<IDevicePushGateway>(sp => new FcmDevicePushGateway(
            new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
            sp.GetRequiredService<IOptions<FcmOptions>>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System));
        return services;
    }
}
