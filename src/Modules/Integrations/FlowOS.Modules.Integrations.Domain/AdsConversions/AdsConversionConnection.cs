// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>
/// What a space's and a teacher's own connection to Meta conversions share (DEC-456, #13976). The two owners are two aggregates, as with
/// Instagram (meta-integration-v2.md §3 item 1): a space's row is tenant-owned, a teacher's is platform-owned, and neither can read as the other.
/// The token is ciphertext made by the Application layer; it is never on an event and never leaves through a read model.
/// </summary>
public abstract class AdsConversionConnection : IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    // Null while disconnected.
    public string? DatasetId { get; private set; }

    public string? AccessTokenRef { get; private set; }

    // The last terms accepted. They stay after a disconnect: they are the record of the instruction the earlier events were sent under.
    public int TermsVersion { get; private set; }
    public DateTimeOffset TermsAcceptedAt { get; private set; }
    public Guid TermsAcceptedByUserId { get; private set; }

    // When the newest event Meta took happened; null until there is one in this dataset. Written by the sender, past the aggregate.
    public DateTimeOffset? LastEventAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsConnected => AccessTokenRef is not null;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>Connects, or replaces the dataset and the token of a live connection: both are the same act and need the terms accepted.</summary>
    public void Connect(MetaDatasetId datasetId, string accessTokenRef, AcceptedProcessingTerms terms, DateTimeOffset now)
    {
        // default(MetaDatasetId) never went through Parse.
        if (string.IsNullOrEmpty(datasetId.Value))
            throw new InvalidOperationException("ads_conversions.dataset_id_invalid");
        if (string.IsNullOrWhiteSpace(accessTokenRef))
            throw new InvalidOperationException("ads_conversions.token_required");

        if (CreatedAt == default)
            CreatedAt = now;

        // Another dataset has had no event; a new token of the same one changes nothing about it.
        if (DatasetId != datasetId.Value)
            LastEventAt = null;

        DatasetId = datasetId.Value;
        AccessTokenRef = accessTokenRef;
        TermsVersion = terms.Version;
        TermsAcceptedAt = terms.AcceptedAt;
        TermsAcceptedByUserId = terms.AcceptedByUserId;
        UpdatedAt = now;
        _domainEvents.Add(Connected(datasetId.Value, terms, now));
    }

    /// <summary>Stops the sending at once: the token and the dataset id are deleted, not kept. Idempotent.</summary>
    public void Disconnect(DateTimeOffset now)
    {
        if (!IsConnected)
            return;

        DatasetId = null;
        AccessTokenRef = null;
        LastEventAt = null;
        UpdatedAt = now;
        _domainEvents.Add(Disconnected(now));
    }

    private protected abstract object Connected(string datasetId, AcceptedProcessingTerms terms, DateTimeOffset now);

    private protected abstract object Disconnected(DateTimeOffset now);
}
