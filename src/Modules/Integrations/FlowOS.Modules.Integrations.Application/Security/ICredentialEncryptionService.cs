using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Security;

public interface ICredentialEncryptionService
{
    string Encrypt(string plaintext, TenantId tenantId);
    string Decrypt(string ciphertext, TenantId tenantId);
}
