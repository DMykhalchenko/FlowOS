// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.Tests.Unit.App;

internal sealed class DictionaryStore : IShellKeyValueStore
{
    private readonly Dictionary<string, string> _values = [];

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value) => _values[key] = value;

    public void Remove(string key) => _values.Remove(key);
}
