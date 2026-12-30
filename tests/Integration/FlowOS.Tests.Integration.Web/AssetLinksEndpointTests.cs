// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #13812 / ADR-0032 — what lets the native shell finish its sign-in: the app link file, and a client registered on staging and nowhere else by default.
public sealed class AssetLinksEndpointTests
{
    private const string Url = "/.well-known/assetlinks.json";

    [Fact]
    public async Task WithNoAppConfigured_ThereIsNoFile()
    {
        await using var factory = new RobotsWebFactory("Production");
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task TheConfiguredApp_IsNamedWithItsCertificate_AndOneWithoutACertificateIsNot()
    {
        await using var factory = new RobotsWebFactory("Production");
        await using var configured = factory.WithWebHostBuilder(b => b
            .UseSetting("FirstPartyAuth:AndroidApps:0:PackageName", "ua.in.flowos.app")
            .UseSetting("FirstPartyAuth:AndroidApps:0:CertificateFingerprints:0", "AA:BB")
            .UseSetting("FirstPartyAuth:AndroidApps:1:PackageName", "ua.in.flowos.unsigned"));
        using var client = configured.CreateClient();

        var response = await client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var statement = Assert.Single(body.RootElement.EnumerateArray().ToList());
        Assert.Equal("delegate_permission/common.handle_all_urls", Assert.Single(statement.GetProperty("relation").EnumerateArray().ToList()).GetString());
        var target = statement.GetProperty("target");
        Assert.Equal("android_app", target.GetProperty("namespace").GetString());
        Assert.Equal("ua.in.flowos.app", target.GetProperty("package_name").GetString());
        Assert.Equal("AA:BB", Assert.Single(target.GetProperty("sha256_cert_fingerprints").EnumerateArray().ToList()).GetString());
    }

    [Theory]
    [InlineData("Staging", true)]
    [InlineData("Production", false)]
    public async Task TheShell_IsARegisteredClient_OnStagingOnly(string environment, bool registered)
    {
        await using var factory = new RobotsWebFactory(environment);
        await using var scope = factory.Services.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<IFirstPartyClientRegistry>();

        Assert.Equal(registered, clients.IsRegistered("flowos-shell-android", "https://flowos.in.ua/app-link/callback"));
        Assert.False(clients.IsRegistered("flowos-shell-android", "https://flowos.in.ua/app-link/other"));
    }
}
