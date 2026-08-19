// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Commands;

// #3991 — which subject kinds LapseUnattemptedOrdersCommand may announce, supplied by the composition
// root because Payments is the one module that must not know what a subject ref means (ADR-0004).
//
// The sweep announced every order with no settlement row after its window, platform-wide, while only
// membership purchases have a subscriber. An ordinary book-then-pay booking settled at the desk
// legitimately has no payment row until the money is taken, so it crossed the window on merit and its
// announcement was parsed as "not mine" and discarded — one outbox row per unpaid booking order, forever
// (outbox rows are never purged), plus a one-time backfill of the entire history on the first tick after
// deploy. It also made the sweep's log line report a studio's booking volume as a problem count.
//
// A PREFIX list rather than an interpretation: the module still cannot say what "membership-purchase-" is
// FOR, only that somebody upstairs is listening for it. The knowledge stays where the subscribers are
// registered, and what crosses the boundary is an opaque string, exactly as the subject ref itself is.
public sealed class UnattemptedOrderSweepOptions
{
    public IReadOnlyList<string> AnnouncedSubjectPrefixes { get; }

    // Throws at STARTUP rather than degrading, and that is the point of validating here instead of
    // defaulting to an empty list: an unconfigured sweep sweeps nothing, which is indistinguishable from a
    // platform where nothing is ever abandoned — an empty guard reads as protection. A blank entry is
    // refused for the mirror reason: "" is a prefix of every string, so one blank silently restores the
    // platform-wide sweep this type exists to end.
    public UnattemptedOrderSweepOptions(IReadOnlyList<string> announcedSubjectPrefixes)
    {
        if (announcedSubjectPrefixes.Count == 0)
            throw new InvalidOperationException("payments.unattempted_sweep_unconfigured");

        if (announcedSubjectPrefixes.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("payments.unattempted_sweep_prefix_blank");

        AnnouncedSubjectPrefixes = [.. announcedSubjectPrefixes];
    }
}
