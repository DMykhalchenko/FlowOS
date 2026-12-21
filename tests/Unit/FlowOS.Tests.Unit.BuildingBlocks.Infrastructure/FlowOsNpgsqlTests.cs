// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure;

public sealed class FlowOsNpgsqlTests
{
    private const string Platform = "Host=h;Database=flowos_platform;Username=u;Password=p";
    private const string Integrations = "Host=h;Database=flowos_integrations;Username=u;Password=p";

    [Fact]
    public void TheDataSource_CarriesAnExplicitName_ThatIsTheDatabaseAndNeverASecret()
    {
        Assert.Equal("flowos-flowos_platform", FlowOsNpgsql.NameFor(Platform));
    }

    [Fact]
    public void AConnectionStringWithNoHost_StillBuildsADataSource_AndNamesTheMissingHostWhenUsed()
    {
        var withoutHost = "Database=flowos_nohost;Username=u;Password=p";

        var source = FlowOsNpgsql.DataSource(withoutHost);

        Assert.NotNull(source);
        Assert.Contains(FlowOsNpgsql.UnconfiguredHost, FlowOsNpgsql.WithAHost(withoutHost));
        Assert.Equal("flowos-flowos_nohost", FlowOsNpgsql.NameFor(withoutHost));
    }

    [Fact]
    public void TheSameConnectionString_SharesOneDataSource_SoManyContextsShareOnePool()
    {
        Assert.Same(FlowOsNpgsql.DataSource(Platform), FlowOsNpgsql.DataSource(Platform));
    }

    [Fact]
    public void ADifferentDatabase_GetsItsOwnNamedDataSource()
    {
        Assert.NotSame(FlowOsNpgsql.DataSource(Platform), FlowOsNpgsql.DataSource(Integrations));
        Assert.Equal("flowos-flowos_integrations", FlowOsNpgsql.NameFor(Integrations));
    }

    [Fact]
    public void AStringWithNoDatabase_StillGetsAName()
    {
        Assert.Equal("flowos-default", FlowOsNpgsql.NameFor("Host=h;Username=u;Password=p"));
    }
}
