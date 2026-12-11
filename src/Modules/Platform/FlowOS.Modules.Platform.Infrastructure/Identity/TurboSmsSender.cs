// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Platform.Application.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

public sealed class TurboSmsOptions
{
    public const string SectionName = "TurboSms";

    public string? ApiKey { get; set; }

    /// The alphanumeric sender id shown as the message's "from" — must be pre-registered with TurboSMS
    /// before it will accept a send under that name (mirrors EmailOptions.FromAddress needing its
    /// domain authenticated with Brevo first: an unregistered value fails at the PROVIDER, not here).
    public string? Sender { get; set; }

    public const string DefaultBaseUrl = "https://api.turbosms.ua/";

    /// #5344 — blank means "use <see cref="DefaultBaseUrl"/>", and the registration resolves it that way
    /// rather than trusting this initialiser. Every stand passes the key as `${TurboSms__BaseUrl:-}`, so
    /// the variable is PRESENT and EMPTY, and an empty environment value overrides a default set here.
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// #5355 — the ONE definition of "this stand can send an SMS", read by both
    /// <see cref="TurboSmsSender.IsConfigured"/> (which refuses a send) and
    /// <see cref="TurboSmsChannelAvailability"/> (which is what the sign-in door asks before it offers
    /// the channel at all). Two hand-written copies of this predicate would be free to drift, and the
    /// drift is not symmetric: a surface that offers what the handler refuses is a dead control.
    /// BaseUrl is deliberately NOT part of it — it always resolves to DefaultBaseUrl when blank, so it
    /// can never be the reason a send is impossible.
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Sender);
}

// #5147 — DEC-117 ratifies TurboSMS as the SMS reserve channel's provider (owner ruling, 2026-09-05).
//
// Plain HttpClient + System.Text.Json, no vendor SDK — same choice IEmailSender's SMTP implementation
// made and for the same reason: the interface this implements is the boundary the domain/application
// layers see, so nothing here needs to be swappable from inside this class, only behind ISmsSender.
public sealed class TurboSmsSender : ISmsSender
{
    private readonly HttpClient _httpClient;
    private readonly TurboSmsOptions _options;
    private readonly ILogger<TurboSmsSender> _logger;

    public TurboSmsSender(HttpClient httpClient, IOptions<TurboSmsOptions> options, ILogger<TurboSmsSender> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task<bool> SendAsync(SmsMessage message, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
            return false;

        // TurboSMS takes the recipient WITHOUT the leading '+' — the AccountPhoneKey value always has
        // one, so this strips it rather than asking the caller to know the provider's own convention.
        var recipient = message.To.TrimStart('+');

        // D42-C4: the length in segments is counted before the send and logged without the text — the provider bills by the segment.
        var segments = SmsSegments.Measure(message.Text).Segments;

        using var request = new HttpRequestMessage(HttpMethod.Post, "message/send.json")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey) },
            Content = JsonContent.Create(new TurboSmsSendRequest(
                [recipient], new TurboSmsSendRequestBody(_options.Sender!, message.Text))),
        };

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "TurboSMS send failed (transport); treating as transient.");
            return false;
        }

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("TurboSMS send failed with HTTP {StatusCode}.", (int)response.StatusCode);
            return false;
        }

        var body = await response.Content
            .ReadFromJsonAsync<TurboSmsSendResponse>(cancellationToken)
            .ConfigureAwait(false);

        // response_code 0 is the generic cross-API "OK" marker, but message/send.json's OWN success
        // codes are 800/801 (SUCCESS_MESSAGE_ACCEPTED/SUCCESS_MESSAGE_SENT) — measured on prod: 9 of
        // 10 real sends came back 801 and were logged as refusals by a check that only accepted 0.
        // 802/803 (PARTIAL_ACCEPTED/PARTIAL_SENT) are deliberately excluded: they mean some recipients
        // were dropped, and every send here has exactly one recipient, so "partial" for a single
        // recipient means it was the one dropped.
        var succeeded = body is not null && body.ResponseCode is 0 or 800 or 801;
        if (!succeeded)
        {
            _logger.LogWarning(
                "TurboSMS refused the message: {ResponseStatus} ({ResponseCode}).",
                body?.ResponseStatus, body?.ResponseCode);
            return false;
        }

        // An accepted send used to leave no line at all (flowos-ops#2262),
        // so "TurboSMS accepted it but it never arrived" read exactly like "no send was attempted". The
        // message id is what TurboSMS support and its delivery report are looked up by. Recipient and text
        // are deliberately NOT logged — the text IS the one-time code.
        _logger.LogInformation(
            "TurboSMS accepted the message: {ResponseStatus} ({ResponseCode}), message id {MessageId}, {Segments} segment(s).",
            body!.ResponseStatus, body.ResponseCode, body.ResponseResult?.FirstOrDefault()?.MessageId, segments);

        return true;
    }

    private sealed record TurboSmsSendRequest(
        [property: JsonPropertyName("recipients")] IReadOnlyList<string> Recipients,
        [property: JsonPropertyName("sms")] TurboSmsSendRequestBody Sms);

    private sealed record TurboSmsSendRequestBody(
        [property: JsonPropertyName("sender")] string Sender,
        [property: JsonPropertyName("text")] string Text);

    private sealed record TurboSmsSendResponse(
        [property: JsonPropertyName("response_code")] int ResponseCode,
        [property: JsonPropertyName("response_status")] string? ResponseStatus,
        [property: JsonPropertyName("response_result")] IReadOnlyList<TurboSmsRecipientResult>? ResponseResult = null);

    private sealed record TurboSmsRecipientResult(
        [property: JsonPropertyName("message_id")] string? MessageId);
}
