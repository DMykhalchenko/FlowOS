// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Security;

public interface ICredentialEncryptionService
{
    string Encrypt(string plaintext, PlatformActorId actorId);
    string Decrypt(string ciphertext, PlatformActorId actorId);
}
