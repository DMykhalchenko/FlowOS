// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>
/// Whether what was recorded has really happened. The booking and the purchase belong to other modules, so the composition root answers.
/// </summary>
public interface IAdsConversionFacts
{
    Task<AdsConversionFact> ReadAsync(AdsRecipient recipient, AdsConversionKind kind, Guid subjectId, CancellationToken cancellationToken);
}

public abstract record AdsConversionFact
{
    private AdsConversionFact() { }

    /// <summary>Not yet: the money has not come.</summary>
    public sealed record Waiting : AdsConversionFact;

    /// <summary>It was cancelled, never paid for, or no longer exists: there is nothing to tell.</summary>
    public sealed record WillNotHappen : AdsConversionFact;

    /// <param name="OwnerPage">The public page of the space or the teacher: an address without a class or a plan in it.</param>
    public sealed record Happened(DateTimeOffset At, string OwnerPage, long? PaidKopecks) : AdsConversionFact;
}
