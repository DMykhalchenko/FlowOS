// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// Everything <see cref="ISigningDocumentRenderer.RenderLicenceContractAsync"/> needs to build the licence
/// contract PDF (#6035). <see cref="Text"/> is how the ContentHub-published body reaches the renderer —
/// the renderer itself never resolves it and never references ContentHub.
/// </summary>
public sealed record LicenceContractRenderInput(
    LicenceContractText Text,
    string SubjectDisplayName,
    SigningIdentity Signer);
