using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Tests.Architecture.Web;
using FlowOS.Web.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Architecture.Workers;

/// <summary>
/// Regression guard for #3948: fourteen background workers, zero health checks — a worker could not be
/// observed to be running at all, and the argument is not tidiness. PaymentExpiryWorker is the documented
/// breaker of the #3408 deadlock (a stranded Pending row blocks credential rotation tenant-wide, and the
/// credential change is the only thing that would ever let that payment settle), and OutboxDrainWorker is
/// the delivery path for every domain event in the system. If either dies silently, nothing reports it.
///
/// The guard reads the REAL composition root through WebApplicationFactory rather than reflecting over
/// assemblies, because the failure being prevented is a registration one: a new
/// <c>AddHostedService&lt;T&gt;</c> that nobody thought to make observable. A type-scan would pass for a
/// worker class that was written correctly and then registered the old way.
/// </summary>
public sealed class WorkerHeartbeatCoverageGuardTests : IDisposable
{
    /// <summary>
    /// Hosted services that are NOT periodic and so have no cadence to be silent against. Add to this only
    /// for a service that genuinely runs once at start and exits — anything with a timer belongs in
    /// <c>AddHeartbeatWorker</c>.
    /// </summary>
    private static readonly HashSet<string> OneShotHostedServices = new(StringComparer.Ordinal)
    {
        // Logs the resolved JWT configuration at start and returns. No loop, nothing to go stale.
        "JwtConfigurationAnnouncer",
        // #6976 — publishes the changelog windows found in the deployed image shortly after start (bounded
        // retries, at most five, five minutes apart) and then returns. No loop and no cadence: a window is
        // published once per deploy, so there is nothing to go stale between ticks.
        "ReleasePublicationWorker",
    };

    /// <summary>
    /// Hosted services that loop but have NO CADENCE — they block waiting for something to arrive, so a
    /// long silence is an idle queue and not a dead worker. A staleness threshold cannot tell those two
    /// apart, which is the one judgement <c>AddHeartbeatWorker</c> exists to make; declaring such a
    /// service one-shot would be a plain untruth in a guard whose whole subject is untrue claims.
    /// <para>
    /// The liveness question does NOT go away here, and a member of this set owes an answer to it in its
    /// own terms — not silence. Each entry names how its death becomes visible.
    /// </para>
    /// </summary>
    private static readonly HashSet<string> EventDrivenHostedServices = new(StringComparer.Ordinal)
    {
        // #5249 — blocks on a Channel of work the anonymous auth doors hand it. Idle for hours by design.
        // Reports its own death: DeferredWorkQueue.ExecuteAsync logs Critical if the drain loop ever ends
        // or faults without a shutdown, which is the only moment the distinction matters — from then on
        // every mail and code enqueued is discarded and no door will say so.
        "DeferredWorkQueue",
        // #7839 — blocks on the outbox LISTEN connection and wakes the drain. Idle for as long as nothing is written, by
        // design. Its death costs LATENCY, not delivery: the outbox drain keeps ticking on its own interval, and that worker
        // has a heartbeat (outbox-drain on /health/deep). It reports itself: every drop and every failed reconnect is a
        // Warning with the retry delay, and a reconnect wakes the drain once.
        "OutboxNotifyListener",
    };

    private static bool IsDeclaredUnheartbeatable(Type t) =>
        OneShotHostedServices.Contains(t.Name) || EventDrivenHostedServices.Contains(t.Name);

    private readonly ScopeGraphWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void EveryHostedServiceIsEitherHeartbeatRegisteredOrDeclaredOneShot()
    {
        var covered = Registrations().Select(r => r.WorkerType).ToHashSet();

        // A graph without the workers would leave nothing to check and pass.
        Assert.Contains(FlowOsHostedServiceTypes(), typeof(PeriodicWorker).IsAssignableFrom);

        var uncovered = FlowOsHostedServiceTypes()
            .Where(t => !covered.Contains(t) && !IsDeclaredUnheartbeatable(t))
            .Select(t => t.FullName!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(uncovered.Count == 0,
            "These hosted services have no worker heartbeat, so nothing can tell a running one from a dead "
            + "one. Derive from PeriodicWorker and register with AddHeartbeatWorker<T>(name, interval), or — "
            + "only if it truly runs once and exits — add it to OneShotHostedServices with the reason; a "
            + "service that loops with no cadence at all goes in EventDrivenHostedServices, which owes a "
            + "stated answer to how its death becomes visible:\n  "
            + string.Join("\n  ", uncovered));
    }

    /// <summary>
    /// The registration scan above has one blind spot, found by emptying the allowlist and watching the
    /// test stay green: a hosted service registered CONDITIONALLY is absent from the composition the test
    /// environment builds. <c>JwtConfigurationAnnouncer</c> is exactly that — <c>AddFlowOsAuthentication</c>
    /// returns early when no JWT signing key is configured, which is the case under Test — so the
    /// registration scan could never have seen it, and an uncovered worker hiding behind any such
    /// condition would pass unnoticed.
    ///
    /// So the population is also taken from the TYPES, which no configuration can hide. The two halves
    /// answer different questions and neither replaces the other: this one asks "does a worker class exist
    /// with no heartbeat", the one above asks "was a worker class registered without one".
    /// </summary>
    [Fact]
    public void EveryHostedServiceTypeInTheProductAssembliesIsCoveredToo()
    {
        var covered = Registrations().Select(r => r.WorkerType).ToHashSet();

        var uncovered = HostedServiceTypesInProductAssemblies()
            .Where(t => !covered.Contains(t) && !IsDeclaredUnheartbeatable(t))
            .Select(t => t.FullName!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        Assert.True(uncovered.Count == 0,
            "These hosted service types have no worker heartbeat (found by type, so a conditional "
            + "registration cannot hide one):\n  " + string.Join("\n  ", uncovered));
    }

    [Fact]
    public void EveryHeartbeatWorkerDerivesFromPeriodicWorker()
    {
        var wrong = Registrations()
            .Where(r => !typeof(PeriodicWorker).IsAssignableFrom(r.WorkerType))
            .Select(r => r.WorkerType.FullName!)
            .ToList();

        Assert.True(wrong.Count == 0,
            "A heartbeat is only stamped by PeriodicWorker's loop. These are registered for one but do not "
            + "derive from it, so they would report a registration and never a tick:\n  " + string.Join("\n  ", wrong));
    }

    [Fact]
    public void EveryWorkerHasItsOwnHealthCheckOnDeepOnly()
    {
        var checks = _factory.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Where(r => r.Tags.Contains("worker"))
            .ToDictionary(r => r.Name, r => r.Tags);

        foreach (var registration in Registrations())
        {
            var name = $"worker:{registration.Name}";
            Assert.True(checks.ContainsKey(name), $"No health check named '{name}' is registered.");

            // Deep only, per the #3948 design point: failing `ready` pulls the instance out of rotation for
            // something rotation cannot fix, and failing `live` restarts the container — which makes a fresh
            // worker sweep at once and erases the evidence that the long-running one was inert.
            Assert.Contains("deep", checks[name]);
            Assert.DoesNotContain("ready", checks[name]);
        }
    }

    /// <summary>
    /// The tag assertions above are NOT enough on their own, and the first version of this guard proved it:
    /// it asserted the worker checks carry no "live" tag and was green while `/health/live` was mapped with
    /// no predicate at all — a null predicate RUNS EVERY REGISTRATION, so every worker check executed there
    /// regardless of its tags. A guard reading one side of a relation whose other side filters on nothing
    /// cannot fail. This one asks the endpoints' own predicates.
    /// </summary>
    [Fact]
    public void TheLiveAndReadyEndpointPredicatesRejectEveryWorkerCheck()
    {
        var workerChecks = _factory.Services
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Where(r => r.Tags.Contains("worker"))
            .ToList();

        Assert.NotEmpty(workerChecks);

        foreach (var check in workerChecks)
        {
            Assert.False(HealthCheckFilters.Live(check),
                $"'{check.Name}' runs on /health/live, whose failure response is a container restart.");
            Assert.False(HealthCheckFilters.Ready(check),
                $"'{check.Name}' runs on /health/ready, which would pull the instance out of rotation.");
            Assert.True(HealthCheckFilters.Deep(check), $"'{check.Name}' does not run on /health/deep at all.");
        }
    }

    [Fact]
    public void EveryWorkerStalenessThresholdDerivesFromItsOwnInterval()
    {
        // Intervals here span five seconds to six hours. One shared constant threshold would be either
        // useless at the short end or blind at the long one, which is why this asserts the RELATION rather
        // than a value.
        foreach (var registration in Registrations())
        {
            Assert.True(registration.Interval > TimeSpan.Zero,
                $"{registration.Name} declares a non-positive interval ({registration.Interval}).");
            Assert.True(registration.StalenessThreshold > registration.Interval,
                $"{registration.Name}'s staleness threshold ({registration.StalenessThreshold}) must exceed its "
                + $"own interval ({registration.Interval}), or one late tick reads as a dead worker.");
        }
    }

    [Fact]
    public void WorkerNamesAreUnique()
    {
        var duplicates = Registrations()
            .GroupBy(r => r.Name, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.True(duplicates.Count == 0,
            "Two workers share a heartbeat name, so one silently overwrites the other's liveness: "
            + string.Join(", ", duplicates));
    }

    [Fact]
    public void ATestHostStartsNoWorkerOrListener_UnlessItAsksFor()
    {
        // No host with working workers is started here: against no database it would fill the log with the errors #13880 removed.
        // The flag-on side is read from the registrations; the quiet host leaves the removal to Program.cs alone.
        using var factory = new ScopeGraphWebFactory { RunsBackgroundWork = true };
        using var quiet = factory.WithWebHostBuilder(builder => builder.UseSetting("Testing:BackgroundWork", "false"));

        var registered = _factory.CapturedServices
            .Where(d => d.ServiceType == typeof(IHostedService) && !d.IsKeyedService)
            .Select(d => d.ImplementationType ?? d.ImplementationFactory?.GetType().GenericTypeArguments[^1])
            .OfType<Type>()
            .ToList();
        var startedQuiet = quiet.Services.GetServices<IHostedService>().Select(s => s.GetType()).ToList();

        Assert.Contains(registered, typeof(PeriodicWorker).IsAssignableFrom);
        Assert.Contains(typeof(OutboxNotifyListener), registered);
        Assert.DoesNotContain(startedQuiet, typeof(PeriodicWorker).IsAssignableFrom);
        Assert.DoesNotContain(typeof(OutboxNotifyListener), startedQuiet);
    }

    private IReadOnlyList<WorkerHeartbeatRegistration> Registrations()
        => _factory.Services.GetServices<WorkerHeartbeatRegistration>().ToList();

    private IEnumerable<Type> FlowOsHostedServiceTypes()
        => _factory.CapturedServices
            .Where(d => d.ServiceType == typeof(IHostedService))
            .Select(d => d.ImplementationType)
            .OfType<Type>()
            .Where(t => IsProductAssembly(t.Assembly))
            .Distinct();

    private IEnumerable<Type> HostedServiceTypesInProductAssemblies()
    {
        // Touching the factory first forces every module assembly to load; a scan of AppDomain assemblies
        // before that sees only whatever the test runner happened to need.
        _ = _factory.CapturedServices;

        return AppDomain.CurrentDomain.GetAssemblies()
            .Where(IsProductAssembly)
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IHostedService).IsAssignableFrom(t))
            .Distinct();
    }

    private static bool IsProductAssembly(System.Reflection.Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return name?.StartsWith("FlowOS", StringComparison.Ordinal) == true
            && !name.Contains(".Tests.", StringComparison.Ordinal);
    }
}
