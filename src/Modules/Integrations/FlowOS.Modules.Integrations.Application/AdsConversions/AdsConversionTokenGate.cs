// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>The check every token passes before it is stored, for a space and for a teacher alike.</summary>
public sealed class AdsConversionTokenGate
{
    private readonly IMetaConversionsApi _api;

    public AdsConversionTokenGate(IMetaConversionsApi api) => _api = api;

    /// <summary>Returns the token to store, or refuses with a reason the person can act on.</summary>
    public async Task<string> EnsureUsableAsync(MetaDatasetId datasetId, string? pastedToken, CancellationToken cancellationToken)
    {
        var token = pastedToken?.Trim() ?? string.Empty;
        if (token.Length == 0)
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.TokenRequired);

        // The token goes into a request header: anything but visible ASCII cannot be one of Meta's and must not reach the header.
        if (!token.All(c => c is > ' ' and <= '~'))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.TokenRefused);

        return await _api.CheckTokenAsync(datasetId, token, cancellationToken).ConfigureAwait(false) switch
        {
            MetaTokenCheck.Refused => throw new InvalidOperationException(DomainErrorCodes.AdsConversions.TokenRefused),
            MetaTokenCheck.Unreachable => throw new InvalidOperationException(DomainErrorCodes.AdsConversions.MetaUnreachable),
            // Inconclusive is let through: refusing it would lock out a token that can send but not read.
            _ => token,
        };
    }
}
