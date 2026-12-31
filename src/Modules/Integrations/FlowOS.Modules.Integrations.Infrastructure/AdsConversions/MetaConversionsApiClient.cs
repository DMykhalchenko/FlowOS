// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

// Typed HttpClient over the Graph API, no SDK. Meta documents no call that checks a Conversions API token without sending an event, so this reads
// the dataset's id and looks only at what the answer says about the TOKEN. The token travels in the Authorization header, never in the address:
// addresses are logged. The log gets Meta's numeric code, never its text.
public sealed partial class MetaConversionsApiClient : IMetaConversionsApi
{
    private const int InvalidTokenCode = 190;
    private const int SessionInvalidCode = 102;

    // Meta's own «try later» codes: unknown, service, and the app, user and call limits.
    private static readonly int[] TryLaterCodes = [1, 2, 4, 17, 32, 613];

    private readonly HttpClient _http;
    private readonly MetaConversionsOptions _options;
    private readonly ILogger<MetaConversionsApiClient> _logger;

    public MetaConversionsApiClient(HttpClient http, IOptions<MetaConversionsOptions> options, ILogger<MetaConversionsApiClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<MetaTokenCheck> CheckTokenAsync(MetaDatasetId datasetId, string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_options.GraphApiBaseUrl}/{datasetId.Value}?fields=id");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return MetaTokenCheck.Accepted;

            var code = ErrorCodeOf(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var verdict = VerdictOf(response.StatusCode, code);
            LogNotAccepted(_logger, (int)response.StatusCode, code, verdict);
            return verdict;
        }
        catch (HttpRequestException)
        {
            return MetaTokenCheck.Unreachable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's own timeout, not the person leaving.
            return MetaTokenCheck.Unreachable;
        }
    }

    private static MetaTokenCheck VerdictOf(HttpStatusCode status, int? code) => code switch
    {
        InvalidTokenCode or SessionInvalidCode => MetaTokenCheck.Refused,
        { } known when TryLaterCodes.Contains(known) => MetaTokenCheck.Unreachable,
        _ when (int)status >= 500 || status is HttpStatusCode.TooManyRequests => MetaTokenCheck.Unreachable,
        // An answer without Meta's error body did not come from the Graph API (a proxy, a block page): it says nothing about the token.
        null => MetaTokenCheck.Unreachable,
        _ => MetaTokenCheck.Inconclusive,
    };

    private static int? ErrorCodeOf(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind is JsonValueKind.Object
                && json.RootElement.TryGetProperty("error", out var error) && error.ValueKind is JsonValueKind.Object
                && error.TryGetProperty("code", out var code) && code.ValueKind is JsonValueKind.Number && code.TryGetInt32(out var value)
                    ? value
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meta did not confirm a conversions token: HTTP {Status}, Graph error {Code}, read as {Verdict}")]
    private static partial void LogNotAccepted(ILogger logger, int status, int? code, MetaTokenCheck verdict);
}
