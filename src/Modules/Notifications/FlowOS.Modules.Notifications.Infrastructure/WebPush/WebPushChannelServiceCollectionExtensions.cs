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
        services.AddSingleton<WebPushClient>();
        services.AddSingleton<IWebPushSender, VapidWebPushSender>();
        return services;
    }
}
