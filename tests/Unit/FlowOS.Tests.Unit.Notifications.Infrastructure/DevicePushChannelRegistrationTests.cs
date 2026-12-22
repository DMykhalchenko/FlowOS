// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.DevicePush;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// net11 3.7 (#11872) — AddDevicePushChannel wires the FCM gateway as IDevicePushGateway and binds «Notifications:DevicePush:Fcm» (the AddWebPushChannel pattern).
public sealed class DevicePushChannelRegistrationTests
{
    private static ServiceProvider Build(params (string Key, string Value)[] config)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(config.Select(c => new KeyValuePair<string, string?>(c.Key, c.Value)))
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddDevicePushChannel()
            .BuildServiceProvider();
    }

    [Fact]
    public void TheGateway_IsTheFcmOne_AndOneInstanceForTheProcess()
    {
        using var provider = Build();

        var gateway = provider.GetRequiredService<IDevicePushGateway>();

        Assert.IsType<FcmDevicePushGateway>(gateway);
        Assert.Same(gateway, provider.GetRequiredService<IDevicePushGateway>());
    }

    [Fact]
    public void WithNoSettings_ItIsNotConfigured()
    {
        using var provider = Build();

        Assert.False(provider.GetRequiredService<IDevicePushGateway>().IsConfigured);
    }

    [Fact]
    public void WithAProjectAndAKey_ItIsConfigured()
    {
        using var rsa = RSA.Create(2048);
        var json = JsonSerializer.Serialize(new Dictionary<string, string> { ["client_email"] = "svc@p.iam.gserviceaccount.com", ["private_key"] = rsa.ExportPkcs8PrivateKeyPem() });
        using var provider = Build(
            ("Notifications:DevicePush:Fcm:ProjectId", "demo-project"),
            ("Notifications:DevicePush:Fcm:ServiceAccountJson", json));

        Assert.True(provider.GetRequiredService<IDevicePushGateway>().IsConfigured);
    }
}
