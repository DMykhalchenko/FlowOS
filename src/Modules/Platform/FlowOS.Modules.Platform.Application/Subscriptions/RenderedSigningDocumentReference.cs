// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// The ISignedArtifactStore reference a rendered (pre-signature) document is stored under (#6036) — a pure
// function of the request's own id, deliberately: DocumentSigningRequest carries no column for it, because
// none is needed when the reference is reconstructible from Id alone. Whoever reads the document back (a
// future "preview before you sign" surface) computes the same string, not a stored one.
public static class RenderedSigningDocumentReference
{
    public static string For(DocumentSigningRequestId id) => $"platform/signing/{id.Value:N}.pdf";
}
