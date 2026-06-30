using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public class SeedingTests
{
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("multi-tenant")]
    public void SeedProfile_KnownProfiles_SelectScenarios(string profile)
        => Assert.NotEmpty(SeedProfile.ScenariosFor(profile));

    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeStudiosWithSchedule(string profile)
        => Assert.Contains("demo-studios-with-schedule", SeedProfile.ScenariosFor(profile));

    [Theory]
    [InlineData("off")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void SeedProfile_OffOrUnknown_SelectsNothing(string? profile)
        => Assert.Empty(SeedProfile.ScenariosFor(profile));

    [Fact]
    public async Task SeedRunner_Production_WithProfile_Throws()
    {
        var runner = new SeedRunner([new RecordingScenario("content-hub-showcase")], NullLogger<SeedRunner>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync("Production", "demo", EmptyProvider(), CancellationToken.None));
    }

    [Fact]
    public async Task SeedRunner_Production_NoProfile_DoesNothing()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);
        await runner.RunAsync("Production", null, EmptyProvider(), CancellationToken.None);
        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task SeedRunner_NonProduction_RunsSelectedScenario()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);
        await runner.RunAsync("Development", "demo", EmptyProvider(), CancellationToken.None);
        Assert.Equal(1, scenario.Calls);
    }

    private static IServiceProvider EmptyProvider() => new ServiceCollection().BuildServiceProvider();

    private sealed class RecordingScenario(string name) : ISeedScenario
    {
        public string Name { get; } = name;
        public int Calls { get; private set; }
        public Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }
}
