// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Security;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Modules.Integrations.Infrastructure.Security;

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

    // Workaround: purpose string encodes tenant ID to ensure credentials are not
    // decryptable across tenants even if the data protection key is shared.
    private IDataProtector Protector(TenantId tenantId)
        => _dataProtectionProvider.CreateProtector($"FlowOS.Integrations.Credentials.{tenantId.Value}");
}
