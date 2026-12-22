// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;

namespace FlowOS.App.PlatformServices;

internal sealed class SecureStorageSecretStore : IShellSecretStore
{
    public Task<string?> GetAsync(string key) => SecureStorage.Default.GetAsync(key);

    public Task SetAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);

    public void Remove(string key) => SecureStorage.Default.Remove(key);
}
