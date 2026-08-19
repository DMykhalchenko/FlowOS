// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// The composition-time declaration of a periodic worker: registered as a singleton by
/// <c>AddHeartbeatWorker&lt;T&gt;</c> alongside the hosted service itself.
/// <para>
/// It exists as a service descriptor rather than only as runtime state so the architecture guard can
/// read it out of the real <see cref="Microsoft.Extensions.DependencyInjection.IServiceCollection"/>
/// without building the host — a new <c>AddHostedService</c> with no matching registration is then a
/// failing test, not a silently unobserved worker.
/// </para>
/// </summary>
public sealed record WorkerHeartbeatRegistration(
    Type WorkerType,
    string Name,
    TimeSpan Interval,
    TimeSpan StalenessThreshold);
