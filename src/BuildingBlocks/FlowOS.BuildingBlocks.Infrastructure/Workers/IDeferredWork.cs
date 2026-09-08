// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// Runs a piece of slow, network-bound work AFTER the response has been written, so the response's
/// DURATION carries no information about which branch produced it.
/// </summary>
/// <remarks>
/// #5249 — an enumeration-hardened door answers identically for a registered and an unregistered
/// identifier, and the body already did. The time did not: each door sent its mail or its SMS on the
/// request thread and only for an account that exists, so the existence bit survived in the latency.
/// Measured 2026-09-08 on staging before this existed, from OUTSIDE and through the same CDN any
/// stranger reaches — 7 interleaved pairs against <c>POST /account/forgot-password</c>: a median of
/// 0.53s for a registered address against 0.16s for an unregistered one, and not one reading from
/// either set falling inside the other's range. A ratio anyone can read off a stopwatch, so the
/// existence bit needed no statistics to recover.
/// <para>
/// Enqueuing is deliberately the LAST thing a door does with the account: the branch that has work to
/// do hands it over in microseconds and returns, so both branches now differ only by a database
/// lookup they both perform.
/// </para>
/// <para>
/// The queue is bounded and drops when full, rather than growing. These doors are anonymous, so an
/// unbounded queue would let anyone convert requests into memory; and a dropped send is the treatment
/// a FAILED send already gets on all three doors — logged where an operator can act on it, never
/// surfaced, because surfacing it is what would rebuild the oracle.
/// </para>
/// <para>
/// Two limits stated rather than discovered: work still QUEUED when the host shuts down is lost (an item
/// already running is not — it finishes on its own token, and the host's ShutdownTimeout bounds it), and
/// a send that would have failed anyway fails out here instead. Both are the same class of outcome as the
/// failed send every one of these doors already swallows — the person asks again — and neither is a
/// reason for a door to answer differently, which is the one thing that would put the bit back.
/// </para>
/// </remarks>
public interface IDeferredWork
{
    /// <summary>
    /// Queues <paramref name="work"/> to run in its own DI scope. Returns immediately, and returns the
    /// same way whether the item was queued or dropped — a caller that branched on the answer would
    /// reintroduce exactly the leak this exists to close.
    /// </summary>
    /// <param name="name">What this item is, for the log. Never a person's identifier.</param>
    void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work);
}
