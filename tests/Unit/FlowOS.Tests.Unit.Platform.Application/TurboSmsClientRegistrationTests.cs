// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Infrastructure;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// #5344 — every stand passes the SMS keys as `${TurboSms__BaseUrl:-}`, which puts the variable in the
/// environment as an EMPTY string, and an empty environment value overrides the default on the options
/// type. The registration then built `new Uri("")`, which throws while the typed client is being
/// CONSTRUCTED — i.e. during the DI resolve, before TurboSmsSender exists and long before its
/// IsConfigured guard can refuse. SendPhoneVerificationCodeHandler is a parameter of both sign-in doors
/// (#5147, #5322), so an unset key answered every sign-in with a 500.
///
/// The integration suites could not catch this: they register a fake over ISmsSender, which replaces the
/// very registration that fails. This resolves the real one.
public class TurboSmsClientRegistrationTests
{
    [Fact]
    public void BlankBaseUrl_ResolvesTheSenderInsteadOfThrowing()
    {
        using var provider = BuildProvider(baseUrl: string.Empty);

        var sender = provider.GetRequiredService<ISmsSender>();

        Assert.False(sender.IsConfigured);
    }

    [Fact]
    public void BlankBaseUrl_FallsBackToTheProviderDefault()
    {
        using var provider = BuildProvider(baseUrl: "   ");

        var client = provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(nameof(ISmsSender));

        Assert.Equal(new Uri(TurboSmsOptions.DefaultBaseUrl), client.BaseAddress);
    }

    [Fact]
    public void ConfiguredBaseUrl_IsStillHonoured()
    {
        using var provider = BuildProvider(baseUrl: "https://sms.example/");

        var client = provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(nameof(ISmsSender));

        Assert.Equal(new Uri("https://sms.example/"), client.BaseAddress);
    }

    private static ServiceProvider BuildProvider(string baseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Registration only needs the string to exist — nothing here opens a connection.
                ["ConnectionStrings:Platform"] = "Host=localhost;Database=flowos;Username=u;Password=p",
                ["TurboSms:BaseUrl"] = baseUrl,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPlatformInfrastructure(configuration);
        return services.BuildServiceProvider();
    }
}
