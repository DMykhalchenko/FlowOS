// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>
/// The processing terms the connecting person accepted (DEC-456, meta-conversions.md §6): which version, when and who. It is the written
/// instruction FlowOS acts on, so a connection cannot exist without it.
/// </summary>
public sealed record AcceptedProcessingTerms
{
    public int Version { get; }
    public DateTimeOffset AcceptedAt { get; }
    public Guid AcceptedByUserId { get; }

    private AcceptedProcessingTerms(int version, DateTimeOffset acceptedAt, Guid acceptedByUserId)
    {
        Version = version;
        AcceptedAt = acceptedAt;
        AcceptedByUserId = acceptedByUserId;
    }

    public static AcceptedProcessingTerms Accept(int version, Guid acceptedByUserId, DateTimeOffset now)
    {
        if (version < 1 || acceptedByUserId == Guid.Empty)
            throw new InvalidOperationException("ads_conversions.terms_not_accepted");

        return new AcceptedProcessingTerms(version, now, acceptedByUserId);
    }
}
