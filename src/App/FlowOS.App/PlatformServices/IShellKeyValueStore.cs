// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// The device's small key-value store, as far as the cookie jar needs it. MAUI's Preferences in the app, a dictionary in the tests.
public interface IShellKeyValueStore
{
    string? Get(string key);

    void Set(string key, string value);

    void Remove(string key);
}
