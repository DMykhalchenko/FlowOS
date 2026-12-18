// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Leasing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13162 — the page tests register a fake client, so they cannot see a missing registration on the real host (the page would not render): read the host's own.
public sealed class HallRentClientRegistrationTests
{
    [Fact]
    public void TheHostRegistersTheHallRentClient_AsTheRealOne()
    {
        var services = new ServiceCollection();

        services.AddLeasingWeb(new ConfigurationBuilder().Build());

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IHallRentClient));
        Assert.Equal(typeof(HallRentClient), descriptor.ImplementationType);
    }
}
