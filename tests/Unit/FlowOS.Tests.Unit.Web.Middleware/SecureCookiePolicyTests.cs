// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9987 (a DAST finding, #9892) — the session and antiforgery cookies are Secure in Production, Staging and Demo; every other environment (reached over
// plain http on purpose) keeps «same as the request». Each branch has its other beside it.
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
    public void EveryDeployedEnvironment_MarksTheCookiesSecure_AndIsServedOverHttps(string environment)
    {
        Assert.Equal(CookieSecurePolicy.Always, SecureCookiePolicy.For(new Env(environment)));
        Assert.True(SecureCookiePolicy.IsServedOverHttps(new Env(environment)));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Container")]
    [InlineData("Test")]
    [InlineData("anything-else")]
    public void EveryOtherEnvironment_KeepsSameAsRequest_SoSigningInStillWorksOverPlainHttp(string environment)
    {
        Assert.Equal(CookieSecurePolicy.SameAsRequest, SecureCookiePolicy.For(new Env(environment)));
        Assert.False(SecureCookiePolicy.IsServedOverHttps(new Env(environment)));
    }
}
