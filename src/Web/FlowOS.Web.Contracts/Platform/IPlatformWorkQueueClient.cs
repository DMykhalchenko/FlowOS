// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Platform;

/// <summary>
/// The count behind one row of the platform home (#5972). <see cref="Open"/> is <c>null</c> when the count
/// could not be computed — unknown is not zero, and the page renders the two differently.
/// <see cref="IsLowerBound"/> is set when the read that produced the count was capped and hit its cap: the
/// real figure is at least this many, and a capped list that reads as complete is a false completeness.
/// </summary>
public sealed record PlatformQueueCount(int? Open, int? Overdue, bool IsLowerBound = false)
{
    public static PlatformQueueCount Unknown { get; } = new(null, null);

    public bool IsKnown => Open is not null;
}

/// <summary>
/// One count per work queue that exists in the product, each answered independently so a module that does
/// not answer degrades its own row and not the page.
/// </summary>
/// <remarks>
/// Neither method throws for a failed read: a failure IS the answer «unknown». A queue whose feature is not
/// built yet has no method here on purpose — absent is not zero (spec: docs/ui/pages/platform/home/spec.md).
/// </remarks>
public interface IPlatformWorkQueueClient
{
    // #13021 — app versions waiting for the operator's review.
    Task<PlatformQueueCount> CountAppReviewsAsync(CancellationToken cancellationToken);

    Task<PlatformQueueCount> CountPrivacyRequestsAsync(CancellationToken cancellationToken);

    Task<PlatformQueueCount> CountConversionLeadsAsync(CancellationToken cancellationToken);

    Task<PlatformQueueCount> CountFeedbackAsync(CancellationToken cancellationToken);

    // #5987 — the stuck-outbox-events count. No Overdue concept: this is a live queue, not a window
    // (same reasoning /platform/audit gives for having no window).
    Task<PlatformQueueCount> CountStuckOutboxMessagesAsync(CancellationToken cancellationToken);
}
