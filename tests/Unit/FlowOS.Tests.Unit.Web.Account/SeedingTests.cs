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
    [InlineData("reference")]
    public void SeedProfile_KnownProfiles_SelectScenarios(string profile)
        => Assert.NotEmpty(SeedProfile.ScenariosFor(profile));

    // #2819 — the reference («эталон») profile maps to exactly the single-studio «Синтез» scenario.
    [Fact]
    public void SeedProfile_Reference_SelectsOnlySyntez()
    {
        var scenarios = SeedProfile.ScenariosFor("reference");
        Assert.Single(scenarios);
        Assert.Contains("reference-syntez", scenarios);
    }

    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeStudiosWithSchedule(string profile)
        => Assert.Contains("demo-studios-with-schedule", SeedProfile.ScenariosFor(profile));

    // #3127 — the money path (book on a membership → present → seal → visit drawn) is only reachable
    // from seeded data because this scenario runs. Named explicitly: it is the one scenario whose
    // absence reproduces the defect, and "the demo profile is non-empty" would not notice.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeMembershipConsumption(string profile)
        => Assert.Contains("demo-membership-consumption", SeedProfile.ScenariosFor(profile));

    // #3294 — same reasoning one path over: the free-trial badge and the LiqPay prepayment flow are only
    // reachable from seeded data because this scenario runs. TrialEligibilityLookup needs four conditions
    // at once (priced slot, known discipline, policy enabled, mode Free) and renders nothing when any one
    // is missing, so its absence looks identical to the feature being broken.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeTrialClass(string profile)
        => Assert.Contains("demo-trial-class", SeedProfile.ScenariosFor(profile));

    // A profile entry naming a scenario nobody implements is NOT an error at runtime: SeedRunner logs a
    // warning and carries on (SeedRunner.cs:37-41), so the seed completes, looks healthy, and silently
    // omits whatever that scenario was for. That is the exact failure this issue is about — a mechanism
    // the environment cannot reach — so a typo here must fail a test rather than a log line nobody reads.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("multi-tenant")]
    [InlineData("reference")]
    public void SeedProfile_EverySelectedName_IsImplementedByAScenario(string profile)
    {
        var implemented = typeof(SeedProfile).Assembly
            .GetTypes()
            .Where(t => typeof(ISeedScenario).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(t => ((ISeedScenario)Activator.CreateInstance(t)!).Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in SeedProfile.ScenariosFor(profile))
            Assert.Contains(name, implemented);
    }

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

    // #2768 — the post-seed active-facet pass (WearTheHatTheyHoldAsync) must be a soft convenience: a
    // provider with no Identity stack (this very test's empty provider) has no users to re-hat, so the
    // pass no-ops instead of throwing. It regressed exactly here — GetRequiredService<UserManager> on the
    // empty provider took the whole run down — so guard it explicitly, not only via the scenario test above.
    [Fact]
    public async Task SeedRunner_WithoutIdentityStack_CompletesWithoutThrowing()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);

        var ex = await Record.ExceptionAsync(
            () => runner.RunAsync("Development", "demo", EmptyProvider(), CancellationToken.None));

        Assert.Null(ex);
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
