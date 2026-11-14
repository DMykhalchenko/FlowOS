// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Modules.Integrations.Infrastructure.Security;

public sealed class DataProtectionPersonCredentialEncryptionService : IPersonCredentialEncryptionService
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    public DataProtectionPersonCredentialEncryptionService(IDataProtectionProvider dataProtectionProvider)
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

    // The purpose string encodes the person, so a token is never decryptable under another person's id even
    // when the key ring is shared (DEC-364: the connection belongs to the person, not to a space).
    private IDataProtector Protector(PlatformActorId actorId)
        => _dataProtectionProvider.CreateProtector($"FlowOS.Integrations.PersonCredentials.{actorId.Value}");
}
