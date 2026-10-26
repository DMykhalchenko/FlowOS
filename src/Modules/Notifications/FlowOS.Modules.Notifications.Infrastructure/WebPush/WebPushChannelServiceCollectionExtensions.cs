// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WebPush;

namespace FlowOS.Modules.Notifications.Infrastructure.WebPush;

// Registers the Web Push channel (#7454), the AddEmailChannel pattern: bind the VAPID options, the client, and the sender. Called from the
// composition root (Program.cs), not from AddNotificationsInfrastructure, which stays repositories/handlers/DbContext only.
public static class WebPushChannelServiceCollectionExtensions
{
    public static IServiceCollection AddWebPushChannel(this IServiceCollection services)
    {
        services.AddOptions<WebPushOptions>().BindConfiguration(WebPushOptions.SectionName);
        services.AddSingleton<PushConnectionGuard>();
        services.AddSingleton(sp => new WebPushClient(new HttpClient(CreateHandler(sp.GetRequiredService<PushConnectionGuard>()))));
        services.AddSingleton<IWebPushSender, VapidWebPushSender>();
        return services;
    }

    // The push client's own HttpClient (#8653): every connection goes through PushConnectionGuard, redirects are off (a 3xx from a public
    // host must not lead to a private one) and no proxy is used (a proxy would resolve the target itself, past the guard).
    public static SocketsHttpHandler CreateHandler(PushConnectionGuard guard) => new()
    {
        ConnectCallback = guard.ConnectAsync,
        AllowAutoRedirect = false,
        UseProxy = false,
    };
}
