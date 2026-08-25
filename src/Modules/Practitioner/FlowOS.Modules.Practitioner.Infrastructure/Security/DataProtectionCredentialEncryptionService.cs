// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Modules.Practitioner.Infrastructure.Security;

// Same discipline as the Integrations/Messenger/Payments modules' DataProtectionCredentialEncryptionService
// — one copy per module rather than a shared one, so a key compromise in one module's purpose namespace
// cannot decrypt another's. Purpose-scoped by PlatformActorId rather than TenantId: PractitionerIntegration
// is platform-scoped (IPlatformOwned, #4399) — the credential follows the practitioner across every studio,
// so there is no TenantId to scope it by.
public sealed class DataProtectionCredentialEncryptionService : ICredentialEncryptionService
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    public DataProtectionCredentialEncryptionService(IDataProtectionProvider dataProtectionProvider)
        => _dataProtectionProvider = dataProtectionProvider;

    public string Encrypt(string plaintext, PlatformActorId actorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return Protector(actorId).Protect(plaintext);
    }

    public string Decrypt(string ciphertext, PlatformActorId actorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);
        return Protector(actorId).Unprotect(ciphertext);
    }

    // Purpose string encodes the actor id so a token is never decryptable across practitioners even if
    // the data protection key ring is shared.
    private IDataProtector Protector(PlatformActorId actorId)
        => _dataProtectionProvider.CreateProtector($"FlowOS.Practitioner.Credentials.{actorId.Value}");
}
