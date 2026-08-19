// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

public interface IWorkerHeartbeatRegistry
{
    /// <summary>
    /// Anchors a worker's staleness clock. Called once per worker at host start, before any tick, so
    /// that a worker which never runs at all is still visible — a registry populated only by ticks
    /// reports nothing for exactly the worker that failed.
    /// </summary>
    void Start(WorkerHeartbeatRegistration registration);

    void RecordSuccess(string name);

    void RecordFailure(string name, string error);

    WorkerHeartbeat? Get(string name);

    IReadOnlyList<WorkerHeartbeat> Snapshot();
}
