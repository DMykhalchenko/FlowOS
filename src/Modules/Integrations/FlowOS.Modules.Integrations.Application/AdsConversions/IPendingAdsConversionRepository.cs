// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public interface IPendingAdsConversionRepository
{
    /// <summary>Stores it at once; one subject is recorded once per recipient, a repeat changes nothing.</summary>
    Task RecordAsync(PendingAdsConversion conversion, CancellationToken cancellationToken);

    /// <summary>Every recipient's rows, oldest first: BY DESIGN across tenants, one sweep serves all.</summary>
    Task<IReadOnlyList<PendingAdsConversion>> ListAsync(CancellationToken cancellationToken);

    Task DeleteAsync(PendingAdsConversion conversion, CancellationToken cancellationToken);

    Task<bool> AnyForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken);

    /// <summary>What one browser left for one recipient.</summary>
    Task DeleteForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken);

    Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken);

    Task<int> DeleteRecordedBeforeAsync(DateTimeOffset moment, CancellationToken cancellationToken);
}
