using FlowOS.Web;
using System.Text;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3450 — the gate that proves the container Program.cs authors can actually be built.
/// Nothing else in the repo does: OrphanedHandlerGuardTests greps source text, component tests
/// register handlers by hand into their own ServiceCollection, and every WebApplicationFactory here
/// runs in the "Test" environment, where WebApplicationBuilder leaves ValidateOnBuild/ValidateScopes
/// off. So a missing AddScoped shipped green through every gate and surfaced at first use, in front
/// of whoever reached the feature.
///
/// This takes the REAL collection — the one Program.cs filled — and checks it two ways, because
/// neither subsumes the other (measured, not assumed: a service whose constructor throws passes
/// ValidateOnBuild and fails the resolution pass):
///   1. ValidateOnBuild — every descriptor's constructor parameters are registered. It resolves
///      nothing and runs no constructor or factory delegate.
///   2. Resolution in a scope — constructors and factory delegates actually run, and every
///      implementation of a multiply-registered service type is built, not just the last one.
/// Removing one line (AddScoped&lt;ISealedVisitConsumptionPort, …&gt;) fails both, naming the port and
/// each handler that needs it.
/// </summary>
public sealed class ProductionServiceGraphTests(ServiceGraphWebFactory factory) : IClassFixture<ServiceGraphWebFactory>
{
    private readonly ServiceGraphWebFactory _factory = factory;

    // #13880 — a test host drops the workers by default; the two facts below would then stay green over a graph without them.
    [Fact]
    public void TheCapturedGraph_HoldsTheWorkers() =>
        Assert.Contains(_factory.CapturedServices, d => d.ServiceType == typeof(IHostedService) && d.ImplementationType is { } t && typeof(PeriodicWorker).IsAssignableFrom(t));

    [Fact]
    public void ProductionServiceCollection_BuildsUnderValidation()
    {
        var services = CopyOf(_factory.CapturedServices);

        // What WebApplicationBuilder switches on in Development and nowhere else.
        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });

        provider.Dispose();
    }

    [Fact]
    public void EveryFlowOsRegistration_Constructs_InAScope()
    {
        var services = CopyOf(_factory.CapturedServices);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
        });
        using var scope = provider.CreateScope();

        var failures = new StringBuilder();

        foreach (var serviceType in FlowOsServiceTypes(services))
        {
            try
            {
                // GetServices, not GetService: a service type with several implementations
                // (ISeedScenario, IOutboxEventHandler, IHostedService) constructs all of them.
                _ = scope.ServiceProvider.GetServices(serviceType).ToList();
            }
            catch (Exception ex)
            {
                failures.AppendLine($"{serviceType.FullName}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        Assert.True(failures.Length == 0, $"Registrations that cannot be constructed:{Environment.NewLine}{failures}");
    }

    /// <summary>
    /// Service types to resolve: those FlowOS owns, plus those a FlowOS type implements. The second
    /// half is not decoration — AddHostedService&lt;FlowOS…Worker&gt;() registers the *Microsoft* service
    /// type IHostedService, so filtering on the service type alone would construct no worker at all.
    /// Open generics are excluded (constructible only closed), as are keyed registrations, which
    /// cannot be resolved without their key. Both remain unproven here.
    /// </summary>
    private static IEnumerable<Type> FlowOsServiceTypes(IServiceCollection services) =>
        services
            .Where(d => !d.IsKeyedService)
            .Where(d => IsFlowOs(d.ServiceType) || (d.ImplementationType is not null && IsFlowOs(d.ImplementationType)))
            .Select(d => d.ServiceType)
            .Where(t => !t.ContainsGenericParameters)
            .Distinct();

    private static bool IsFlowOs(Type type) =>
        type.Assembly.GetName().Name?.StartsWith("FlowOS", StringComparison.Ordinal) == true;

    /// <summary>
    /// A copy so the providers built here are independent of the one the running host built and
    /// disposes: this test owns the singletons it creates. Descriptor-for-descriptor — the graph
    /// under test is the production graph, unchanged.
    /// </summary>
    private static ServiceCollection CopyOf(IServiceCollection source)
    {
        var copy = new ServiceCollection();
        ICollection<ServiceDescriptor> sink = copy;
        foreach (var descriptor in source)
        {
            sink.Add(descriptor);
        }

        return copy;
    }
}

public sealed class ServiceGraphWebFactory : WebApplicationFactory<Program>
{
    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    private IServiceCollection? _captured;

    /// <summary>The collection Program.cs filled, captured before the host builds its provider.</summary>
    public IServiceCollection CapturedServices
    {
        get
        {
            _ = Services; // forces the host to build, which runs the capture below
            return _captured ?? throw new InvalidOperationException("service collection was not captured");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.UseSetting("Testing:BackgroundWork", "true");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        // Runs after Program.cs has registered everything, so this is the production graph.
        builder.ConfigureTestServices(services =>
        {
            _captured = new ServiceCollection();
            foreach (var descriptor in services)
                _captured.Add(descriptor);

            // The graph is read above; the host itself runs none of it.
            services.RemoveBackgroundWork();
        });
    }
}
