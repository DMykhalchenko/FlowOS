// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.Security;

// For a credential that belongs to a PERSON, not a tenant (DEC-364): the purpose string encodes the actor, so a
// token is not decryptable under another person's id even when the key ring is shared.
public interface IPersonCredentialEncryptionService
{
    string Encrypt(string plaintext, PlatformActorId actorId);
    string Decrypt(string ciphertext, PlatformActorId actorId);
}
