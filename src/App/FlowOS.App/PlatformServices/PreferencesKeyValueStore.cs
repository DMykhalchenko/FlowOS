// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

public sealed class PreferencesKeyValueStore : IShellKeyValueStore
{
    public string? Get(string key) => Preferences.Default.ContainsKey(key) ? Preferences.Default.Get<string?>(key, null) : null;

    public void Set(string key, string value) => Preferences.Default.Set(key, value);

    public void Remove(string key) => Preferences.Default.Remove(key);
}
