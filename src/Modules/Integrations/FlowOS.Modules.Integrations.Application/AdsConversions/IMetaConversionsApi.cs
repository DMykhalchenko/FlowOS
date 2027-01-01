// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>What Meta said about a token.</summary>
public enum MetaTokenCheck
{
    Accepted,

    // Meta says the token itself is not valid.
    Refused,

    // No answer about the token: a timeout, a dropped connection, a Meta failure or its rate limit.
    Unreachable,

    // Meta answered, but not about the token: one made for a single dataset may be able to send events and not to read the dataset.
    Inconclusive,
}

public interface IMetaConversionsApi
{
    /// <summary>Asks Meta whether it accepts the token. Sends no event.</summary>
    Task<MetaTokenCheck> CheckTokenAsync(MetaDatasetId datasetId, string accessToken, CancellationToken cancellationToken);

    Task<MetaSendOutcome> SendEventAsync(MetaDatasetId datasetId, string accessToken, MetaConversionEvent conversion, CancellationToken cancellationToken);
}
