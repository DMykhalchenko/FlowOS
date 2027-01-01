// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>
/// A booking or a purchase of a visitor who gave the permission, until Meta is told about it (DEC-456, #13976). It holds neither the click mark
/// nor the user agent: both are read from the <see cref="AdClickPermission"/> at the moment of sending, so a refusal, a disconnect and the end
/// of the seven days stop the sending without touching this row. The recipient owns the row, so the two shapes are two aggregates.
/// </summary>
public abstract class PendingAdsConversion
{
    /// <summary>The event id Meta gets. A repeated sending carries the same one, and Meta counts it once.</summary>
    public Guid Id { get; private set; }

    public Guid VisitorKey { get; private set; }
    public AdsConversionKind Kind { get; private set; }

    /// <summary>The booking, the purchase or the order. Never sent.</summary>
    public Guid SubjectId { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    private protected void Record(Guid visitorKey, AdsConversionKind kind, Guid subjectId, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(visitorKey, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(subjectId, Guid.Empty);
        Id = Guid.NewGuid();
        VisitorKey = visitorKey;
        Kind = kind;
        SubjectId = subjectId;
        RecordedAt = now;
    }
}
