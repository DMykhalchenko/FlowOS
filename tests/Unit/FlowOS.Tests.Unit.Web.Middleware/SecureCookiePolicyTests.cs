// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9987 (a DAST finding, #9892) — the session and antiforgery cookies are Secure in every deployed environment; only the two reached over
// plain http on purpose (a developer's machine, the local container) keep «same as the request». Each branch has its other beside it.
public sealed class SecureCookiePolicyTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "FlowOS.Web";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Demo")]
    [InlineData("Testing")]
    [InlineData("anything-else")]
    public void EveryDeployedEnvironment_MarksTheCookiesSecure(string environment) =>
        Assert.Equal(CookieSecurePolicy.Always, SecureCookiePolicy.For(new Env(environment)));

    [Theory]
    [InlineData("Development")]
    [InlineData("Container")]
    public void TheTwoPlainHttpEnvironments_KeepSameAsRequest_SoSigningInStillWorksThere(string environment) =>
        Assert.Equal(CookieSecurePolicy.SameAsRequest, SecureCookiePolicy.For(new Env(environment)));
}
