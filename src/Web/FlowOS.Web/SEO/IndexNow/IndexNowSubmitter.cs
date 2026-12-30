// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.SEO.IndexNow;

/// <summary>Announces a changed public URL to the IndexNow API (#5628).</summary>
internal interface IIndexNowSubmitter
{
    /// <summary>
    /// Submit one site-root-relative path, e.g. <c>/pages/syntez/pro-prostir</c>. Never throws.
    /// </summary>
    Task SubmitAsync(string path, CancellationToken ct);

    /// <summary>
    /// Submit several paths in one request (#13859). True only when the API accepted them, so the caller knows what to send again. Throws only on cancellation.
    /// </summary>
    Task<bool> SubmitManyAsync(IReadOnlyList<string> paths, CancellationToken ct);
}

/// <inheritdoc />
internal sealed class IndexNowSubmitter : IIndexNowSubmitter
{
    private readonly HttpClient _http;
    private readonly IndexNowOptions _options;
    private readonly IConfiguration _configuration;
    private readonly ILogger<IndexNowSubmitter> _logger;

    public IndexNowSubmitter(
        HttpClient http,
        IOptions<IndexNowOptions> options,
        IConfiguration configuration,
        ILogger<IndexNowSubmitter> logger)
    {
        _http = http;
        _options = options.Value;
        _configuration = configuration;
        _logger = logger;
    }

    public Task SubmitAsync(string path, CancellationToken ct) => SubmitManyAsync([path], ct);

    public async Task<bool> SubmitManyAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        if (paths.Count == 0)
            return true;

        // Configured-ness is re-checked here and not only at registration, because this type is also
        // reachable from a test and from a future caller that did not read the registration code.
        if (!_options.IsConfigured)
            return false;

        var path = paths.Count == 1 ? paths[0] : $"{paths[0]} and {paths.Count - 1} more";

        // Seo:BaseUrl, not the request host: this runs on the outbox worker, where there is no request.
        // Without it there is no absolute URL to announce and nothing honest to do — announcing a path
        // against a guessed host is how a stand tells a search engine about the wrong site.
        var baseUrl = FlowOS.Web.Presentation.PublicOrigin.Configured(_configuration);
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            _logger.LogWarning(
                "IndexNow key is configured but Seo:BaseUrl is not, so {Path} cannot be announced. "
                + "The key is only meaningful for the host that serves it.",
                path);
            return false;
        }

        var host = new Uri(baseUrl).Host;
        var payload = new IndexNowSubmission(
            Host: host,
            Key: _options.Key,
            KeyLocation: $"{baseUrl}/{_options.Key}.txt",
            UrlList: [.. paths.Select(p => baseUrl + p)]);

        try
        {
            using var response = await _http.PostAsJsonAsync(_options.Endpoint, payload, ct)
                .ConfigureAwait(false);

            // 200 and 202 are both success per the protocol — 202 means "accepted, key validation
            // pending", which is the ordinary answer for the first submission after a key is published.
            if (response.IsSuccessStatusCode)
                _logger.LogInformation(
                    "IndexNow accepted {Path} ({Status}).", path, (int)response.StatusCode);
            else
                _logger.LogWarning(
                    "IndexNow refused {Path} with {Status}. 403 means the key file is not reachable at "
                    + "{KeyLocation}; 422 means the key or the URL does not match this host.",
                    path, (int)response.StatusCode, payload.KeyLocation);

            return response.IsSuccessStatusCode;
        }
        // An HTTP timeout arrives as a cancellation nobody asked for, so the token decides and not the exception type.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Deliberately swallowed, and this is the load-bearing line in the file. This runs inside an
            // outbox handler, and an outbox handler that throws takes down EVERY co-subscriber of that
            // same message — so a search-engine ping failing would stop a notification from being sent.
            // A missed announcement costs a slower crawl; a thrown one costs unrelated features.
            _logger.LogWarning(ex, "IndexNow submission for {Path} failed. The page is unaffected.", path);
            return false;
        }
    }

    // Property names are the protocol's, which is camelCase on the wire; JsonSerializer's web defaults
    // (used by PostAsJsonAsync) already camel-case these, so no attributes are needed.
    private sealed record IndexNowSubmission(
        string Host,
        string Key,
        string KeyLocation,
        IReadOnlyList<string> UrlList);
}
