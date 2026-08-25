// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// Placeholder for #4415 (encrypted credential storage). EncryptedValue is opaque to the domain — it is
// produced by the module's credential-encryption service before this value object is constructed, and
// the aggregate never decrypts it. Never place on a domain event (integration-ownership-blueprint.md
// invariant: "credentials encrypted at rest; never exposed in domain events").
public readonly record struct OAuthCredential(string EncryptedValue)
{
    public static OAuthCredential From(string encryptedValue)
    {
        if (string.IsNullOrWhiteSpace(encryptedValue))
            throw new InvalidOperationException("practitioner_integration.credential_required");

        return new OAuthCredential(encryptedValue);
    }
}
