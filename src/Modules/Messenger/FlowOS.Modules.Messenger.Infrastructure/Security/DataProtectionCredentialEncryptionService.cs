// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Modules.Messenger.Infrastructure.Security;

// Same discipline as TelegramBotConfig.BotToken and the Integrations/Payments modules'
// DataProtectionCredentialEncryptionService — one copy per module rather than a shared one, so a key
// compromise in one module's purpose namespace cannot decrypt another's.
public sealed class DataProtectionCredentialEncryptionService : ICredentialEncryptionService
{
    private readonly IDataProtectionProvider _dataProtectionProvider;

    public DataProtectionCredentialEncryptionService(IDataProtectionProvider dataProtectionProvider)
        => _dataProtectionProvider = dataProtectionProvider;

    public string Encrypt(string plaintext, TenantId tenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return Protector(tenantId).Protect(plaintext);
    }

    public string Decrypt(string ciphertext, TenantId tenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);
        return Protector(tenantId).Unprotect(ciphertext);
    }

    // Purpose string encodes the tenant id so a token is never decryptable across tenants even if the
    // data protection key ring is shared.
    private IDataProtector Protector(TenantId tenantId)
        => _dataProtectionProvider.CreateProtector($"FlowOS.Messenger.Credentials.{tenantId.Value}");
}
