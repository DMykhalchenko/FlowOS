// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// Renders the two document kinds a <c>DocumentSigningRequest</c> can be opened for (#6035, explicitly
/// deferred by #5356/DEC-125). Rendering is deterministic — the same input produces byte-identical
/// output — because a request is meant to render its document ONCE and pin the SHA-256; the request never
/// re-renders to check what it signed.
/// </summary>
public interface ISigningDocumentRenderer
{
    Task<RenderedSigningDocument> RenderPeriodActAsync(
        PeriodActRenderInput input, CancellationToken cancellationToken = default);

    Task<RenderedSigningDocument> RenderLicenceContractAsync(
        LicenceContractRenderInput input, CancellationToken cancellationToken = default);
}
