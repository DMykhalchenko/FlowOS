// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankPublicKeyCache : IMonobankPublicKeyCache
{
    private readonly HttpClient _http;
    private volatile string? _cachedKey;
    private readonly Lock _lock = new();

    public MonobankPublicKeyCache(HttpClient http) => _http = http;

    public async Task<string> GetPublicKeyAsync(CancellationToken cancellationToken)
    {
        string? key;
        lock (_lock) key = _cachedKey;
        if (key is not null)
            return key;

        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock) return _cachedKey!;
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var response = await _http.GetFromJsonAsync<PubKeyResponse>(
            "https://api.monobank.ua/api/merchant/pubkey", cancellationToken).ConfigureAwait(false);

        if (response?.Key is null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankNotConfigured);

        lock (_lock)
            _cachedKey = response.Key;
    }

    private sealed record PubKeyResponse([property: JsonPropertyName("key")] string? Key);
}
