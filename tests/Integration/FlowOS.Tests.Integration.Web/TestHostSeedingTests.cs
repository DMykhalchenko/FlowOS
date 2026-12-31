// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class TestHostSeedingTests(ScenarioWorld world)
{
    private const string Seeded = "content_hub.legal_documents";
    private const string Absent = "content_hub.no_such_table";

    private static readonly IConfiguration Nothing = new ConfigurationBuilder().Build();

    [Fact]
    public async Task ATableThatIsThere_IsSeeded()
    {
        await using var database = Database(world.ConnectionString);

        Assert.False(await Environment("Test").LacksTableAsync(Nothing, database, Seeded));
    }

    [Fact]
    public async Task ADatabaseWithoutTheTable_HasNothingToSeed()
    {
        await using var database = Database(world.ConnectionString);

        Assert.True(await Environment("Test").LacksTableAsync(Nothing, database, Absent));
    }

    [Theory]
    [InlineData("Database=nowhere")]
    [InlineData("Host=flowos-host-not-configured.invalid;Database=nowhere")]
    public async Task AHostWithoutADatabase_HasNothingToSeed(string connectionString)
    {
        await using var database = Database(connectionString);

        Assert.True(await Environment("Test").LacksTableAsync(Nothing, database, Seeded));
    }

    [Fact]
    public async Task OutsideTheTestEnvironment_TheSeedingIsAlwaysTried()
    {
        await using var database = Database("Database=nowhere");

        Assert.False(await Environment("Production").LacksTableAsync(Nothing, database, Seeded));
    }

    [Fact]
    public async Task ATestHostThatRunsAsProduction_AsksWithTheSetting()
    {
        await using var database = Database("Database=nowhere");
        var asked = new ConfigurationBuilder().AddInMemoryCollection([new("Testing:SeedOnlyExistingTables", "true")]).Build();

        Assert.True(await Environment("Production").LacksTableAsync(asked, database, Seeded));
    }

    private static HostingEnvironment Environment(string name) => new() { EnvironmentName = name };

    private static ContentHubPlatformDbContext Database(string connectionString) =>
        new(new DbContextOptionsBuilder<ContentHubPlatformDbContext>().UseNpgsql(connectionString).Options);
}
