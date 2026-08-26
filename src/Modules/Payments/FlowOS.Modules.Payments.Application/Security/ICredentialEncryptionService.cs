// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Security;

public interface ICredentialEncryptionService
{
    string Encrypt(string plaintext, ConnectionOwner owner);
    string Decrypt(string ciphertext, ConnectionOwner owner);
}
