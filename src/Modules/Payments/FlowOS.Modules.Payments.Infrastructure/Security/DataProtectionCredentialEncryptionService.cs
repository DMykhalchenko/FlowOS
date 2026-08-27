// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Modules.Payments.Infrastructure.Security;

public sealed class DataProtectionCredentialEncryptionService : ICredentialEncryptionService
{
    // DEC-095/ADR-0019 (#4545) — THE STUDIO PURPOSE STRING IS FROZEN, byte for byte.
    //
    // A DataProtection purpose is part of the key derivation, so it is not a label: change it and every
    // credential already stored under the old one stops decrypting. There is no error at deploy time and
    // no failing test — the first symptom is a studio's live payment rail throwing on the next charge,
    // with the plaintext unrecoverable. Staging held 2 rows when this was written and prod was not
    // readable from the authoring host, so "probably none" was never an available argument.
    //
    // Hence the shape below: Studio keeps EXACTLY the pre-#4545 string, and only the new Practitioner
    // case gets a new namespace. CredentialPurposeCompatibilityTests protects this by round-tripping a
    // ciphertext produced under the literal old purpose — a test that fails if anyone ever "tidies" this
    // into one interpolation over Owner.Id.
    private const string StudioPurposePrefix = "FlowOS.Payments.Credentials.";
    private const string PractitionerPurposePrefix = "FlowOS.Payments.Credentials.Practitioner.";

    private readonly IDataProtectionProvider _dataProtectionProvider;

    public DataProtectionCredentialEncryptionService(IDataProtectionProvider dataProtectionProvider)
        => _dataProtectionProvider = dataProtectionProvider;

    public string Encrypt(string plaintext, ConnectionOwner owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return Protector(owner).Protect(plaintext);
    }

    public string Decrypt(string ciphertext, ConnectionOwner owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);
        return Protector(owner).Unprotect(ciphertext);
    }

    // Workaround: the purpose string encodes the OWNER so credentials are not decryptable across owners
    // even if the data protection key is shared. Two owners of different kinds could hold the same Guid,
    // so the kind has to be part of the purpose — otherwise a practitioner and a studio sharing a Guid
    // would share a key, which is the cross-tenant leak this purpose exists to prevent, wearing a
    // different name.
    private IDataProtector Protector(ConnectionOwner owner) => owner.Kind switch
    {
        ConnectionOwnerKind.Studio => _dataProtectionProvider.CreateProtector($"{StudioPurposePrefix}{owner.Id}"),
        ConnectionOwnerKind.Practitioner => _dataProtectionProvider.CreateProtector($"{PractitionerPurposePrefix}{owner.Id}"),
        _ => throw new InvalidOperationException($"payment.unmapped_credential_owner_kind:{owner.Kind}"),
    };
}
