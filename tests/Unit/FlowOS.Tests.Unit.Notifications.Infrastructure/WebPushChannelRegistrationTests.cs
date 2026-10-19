// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.WebPush;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// #7454 — AddWebPushChannel wires the VAPID sender as IWebPushSender and binds its options (the AddEmailChannel pattern).
public sealed class WebPushChannelRegistrationTests
{
    private static ServiceProvider Build(params (string Key, string Value)[] config)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(config.Select(c => new KeyValuePair<string, string?>(c.Key, c.Value)))
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddWebPushChannel()
            .BuildServiceProvider();
    }

    [Fact]
    public void IWebPushSender_ResolvesToTheVapidSender()
        => Assert.IsType<VapidWebPushSender>(Build().GetRequiredService<IWebPushSender>());

    [Fact]
    public void IsConfigured_IsFalseWithNoKeys_AndTrueWhenAllThreeAreSet()
    {
        Assert.False(Build().GetRequiredService<IWebPushSender>().IsConfigured);

        var configured = Build(
            ("WebPush:Subject", "mailto:ops@flowos.in.ua"),
            ("WebPush:PublicKey", "BPublicKeyBase64Url"),
            ("WebPush:PrivateKey", "PrivateKeyBase64Url"));
        Assert.True(configured.GetRequiredService<IWebPushSender>().IsConfigured);
    }
}
