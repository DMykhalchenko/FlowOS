// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// Composes every registered <see cref="IEmptinessProbe"/> into the account-level tri-state the Users
/// page shows (docs/ui/pages/platform/users/spec.md → *The emptiness indicator*, #5879 second slice).
/// Composed here, in the Web layer, because the person is referenced from about fifteen bounded contexts
/// and no one module's <c>DbContext</c> can join another.
/// </summary>
public interface IEmptinessCalculator
{
    /// <summary>
    /// One account. Prefer <see cref="ComputeManyAsync"/> for a lookup result — it runs the control check
    /// once for the whole batch instead of once per account.
    /// </summary>
    Task<EmptinessState> ComputeAsync(Guid accountId, Guid operatorAccountId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, EmptinessState>> ComputeManyAsync(
        IReadOnlyCollection<Guid> accountIds, Guid operatorAccountId, CancellationToken cancellationToken);
}

public sealed class EmptinessCalculator : IEmptinessCalculator
{
    private readonly IServiceScopeFactory _scopeFactory;

    public EmptinessCalculator(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<EmptinessState> ComputeAsync(
        Guid accountId, Guid operatorAccountId, CancellationToken cancellationToken)
    {
        var result = await ComputeManyAsync([accountId], operatorAccountId, cancellationToken).ConfigureAwait(false);
        return result.GetValueOrDefault(accountId, EmptinessState.Unknown);
    }

    public async Task<IReadOnlyDictionary<Guid, EmptinessState>> ComputeManyAsync(
        IReadOnlyCollection<Guid> accountIds, Guid operatorAccountId, CancellationToken cancellationToken)
    {
        var distinctIds = accountIds.Distinct().ToList();
        if (distinctIds.Count == 0)
            return new Dictionary<Guid, EmptinessState>();

        // The control: the SAME probe set run against the operator's OWN account, once for the whole
        // batch. If the identity probe — the one guaranteed non-zero for a signed-in operator
        // (OpenIddictSubjectEmptinessProbe, Platform) — does not come back non-zero, the scope is wrong
        // (a probe resolving the wrong actor, a query that matches nothing) and NOTHING in this batch may
        // read «Порожній» (spec, point 3).
        var control = await RunAsync(operatorAccountId, cancellationToken).ConfigureAwait(false);
        var identity = control.FirstOrDefault(p => p.IsIdentitySignal);
        if (identity.Answer != ProbeAnswer.NonZero)
            return distinctIds.ToDictionary(id => id, _ => EmptinessState.Unknown);

        var map = new Dictionary<Guid, EmptinessState>(distinctIds.Count);
        foreach (var id in distinctIds)
        {
            var subject = await RunAsync(id, cancellationToken).ConfigureAwait(false);
            map[id] = subject.Count == 0 ? EmptinessState.Unknown // no probe registered at all — never silently "empty"
                : subject.Any(p => p.Answer == ProbeAnswer.Unknown) ? EmptinessState.Unknown
                : subject.Any(p => p.Answer == ProbeAnswer.NonZero) ? EmptinessState.HasData
                : EmptinessState.Empty;
        }
        return map;
    }

    // One scope, every registered probe run SEQUENTIALLY against it — never concurrently, so this does
    // not repeat the ADR-0014 hazard (a shared DbContext raced by overlapping callers): each probe's
    // DbContext is a DIFFERENT type from every other module's, resolved once per source and queried one
    // at a time, not the one circuit-scoped instance overlapping async component work would race.
    private async Task<IReadOnlyList<ProbeOutcome>> RunAsync(Guid actorGuid, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var probes = scope.ServiceProvider.GetServices<IEmptinessProbe>().ToList();
        var actor = PlatformActorId.From(actorGuid);
        var outcomes = new List<ProbeOutcome>(probes.Count);
        foreach (var probe in probes)
        {
            ProbeAnswer answer;
            try
            {
                answer = await probe.ProbeAsync(actor, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                answer = ProbeAnswer.Unknown;
            }
            outcomes.Add(new ProbeOutcome(probe.SourceName, probe.IsIdentitySignal, answer));
        }
        return outcomes;
    }

    private readonly record struct ProbeOutcome(string SourceName, bool IsIdentitySignal, ProbeAnswer Answer);
}
