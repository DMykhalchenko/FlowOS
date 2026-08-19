// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// The single constructor parameter a <see cref="PeriodicWorker"/> takes for its heartbeat, so adding
/// liveness to a worker costs one ctor argument rather than three.
/// </summary>
public sealed class WorkerHeartbeatContext
{
    private readonly IReadOnlyDictionary<Type, WorkerHeartbeatRegistration> _byWorkerType;

    public WorkerHeartbeatContext(IWorkerHeartbeatRegistry registry, IEnumerable<WorkerHeartbeatRegistration> registrations)
    {
        Registry = registry;

        // Grouped rather than ToDictionary'd: a worker registered twice would otherwise fail the FIRST
        // PeriodicWorker construction with a bare "An item with the same key has already been added",
        // naming neither call site — and the same double registration also adds the hosted service twice,
        // so two instances would sweep concurrently. Say that instead.
        var byType = registrations.GroupBy(r => r.WorkerType).ToList();
        var duplicated = byType.Where(g => g.Count() > 1).Select(g => g.Key.FullName).ToList();
        if (duplicated.Count > 0)
            throw new InvalidOperationException(
                $"workers.duplicate_heartbeat_registration:{string.Join(",", duplicated)} — AddHeartbeatWorker "
                + "was called more than once for the same worker, which also registers its hosted service twice.");

        _byWorkerType = byType.ToDictionary(g => g.Key, g => g.Single());
    }

    public IWorkerHeartbeatRegistry Registry { get; }

    public WorkerHeartbeatRegistration For(Type workerType)
        => _byWorkerType.TryGetValue(workerType, out var registration)
            ? registration
            : throw new InvalidOperationException(
                $"workers.no_heartbeat_registration:{workerType.Name} — register it with AddHeartbeatWorker<{workerType.Name}>(...) instead of AddHostedService<{workerType.Name}>().");
}
