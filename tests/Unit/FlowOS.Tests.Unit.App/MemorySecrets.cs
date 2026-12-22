// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;

namespace FlowOS.Tests.Unit.App;

internal sealed class MemorySecrets : IShellSecretStore
{
    private readonly Dictionary<string, string> _values = [];

    public Func<string?>? OnGet { get; set; }

    public bool Has(string key) => _values.ContainsKey(key);

    public string? Raw(string key) => _values.GetValueOrDefault(key);

    public void Put(string key, string value) => _values[key] = value;

    public Task<string?> GetAsync(string key) => Task.FromResult(OnGet is { } fail ? fail() : _values.GetValueOrDefault(key));

    public Task SetAsync(string key, string value)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public void Remove(string key) => _values.Remove(key);
}
