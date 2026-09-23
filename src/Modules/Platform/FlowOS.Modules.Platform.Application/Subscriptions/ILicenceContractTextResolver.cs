// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// Port for the currently-published licence-contract text (#6035), mirroring
/// <c>FlowOS.Modules.Platform.Application.Billing.IAcceptedTermsResolver</c>'s own reason for being a
/// port rather than a query: the text is published by ContentHub and Platform does not reference it (nor
/// should). The implementation lives in the composition root, the only layer that sees both.
/// </summary>
public interface ILicenceContractTextResolver
{
    /// <summary>Null when no licence-contract document has been published — an ordinary state a caller
    /// that requires one (e.g. opening a signing request) refuses on; this port reports what it found.</summary>
    Task<LicenceContractText?> ResolveCurrentAsync(string locale, CancellationToken cancellationToken = default);
}
