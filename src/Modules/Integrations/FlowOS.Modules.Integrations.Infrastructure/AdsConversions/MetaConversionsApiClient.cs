// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

    public async Task<MetaSendOutcome> SendEventAsync(
        MetaDatasetId datasetId, string accessToken, MetaConversionEvent conversion, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.GraphApiBaseUrl}/{datasetId.Value}/events")
        {
            Content = JsonContent.Create(PayloadOf(conversion)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
                return MetaSendOutcome.Accepted;

            var code = ErrorCodeOf(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var outcome = VerdictOf(response.StatusCode, code) is MetaTokenCheck.Unreachable ? MetaSendOutcome.Unreachable : MetaSendOutcome.Refused;
            LogNotSent(_logger, (int)response.StatusCode, code, outcome);
            return outcome;
        }
        catch (HttpRequestException)
        {
            return MetaSendOutcome.Unreachable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return MetaSendOutcome.Unreachable;
        }
    }

    // A dictionary, so a fact that is absent is an absent field and not a null one.
    private static Dictionary<string, object> PayloadOf(MetaConversionEvent conversion)
    {
        var visitor = new Dictionary<string, object> { ["fbc"] = conversion.ClickMark };
        if (conversion.UserAgent is { } userAgent)
            visitor["client_user_agent"] = userAgent;

        var told = new Dictionary<string, object>
        {
            ["event_name"] = conversion.Name,
            ["event_time"] = conversion.At.ToUnixTimeSeconds(),
            ["event_id"] = conversion.Id.ToString("N"),
            ["action_source"] = "website",
            ["event_source_url"] = conversion.PageAddress,
            ["user_data"] = visitor,
        };
        if (conversion.Value is { } value)
            told["custom_data"] = new Dictionary<string, object> { ["currency"] = "UAH", ["value"] = value };

        return new Dictionary<string, object> { ["data"] = new[] { told } };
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meta did not take a conversion: HTTP {Status}, Graph error {Code}, read as {Outcome}")]
    private static partial void LogNotSent(ILogger logger, int status, int? code, MetaSendOutcome outcome);
}
