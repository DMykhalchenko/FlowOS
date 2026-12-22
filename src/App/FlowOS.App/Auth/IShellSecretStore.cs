// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.Auth;

// Where the shell keeps what must not be readable by another app: SecureStorage (the Android Keystore) on the device. The calls are asynchronous because SecureStorage's are.
public interface IShellSecretStore
{
    Task<string?> GetAsync(string key);

    Task SetAsync(string key, string value);

    void Remove(string key);
}
