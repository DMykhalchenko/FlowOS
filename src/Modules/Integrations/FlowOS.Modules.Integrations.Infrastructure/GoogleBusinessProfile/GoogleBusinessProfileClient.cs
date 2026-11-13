// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;

namespace FlowOS.Modules.Integrations.Infrastructure.GoogleBusinessProfile;

// #10258 (G4) — the Business Profile REST APIs over a plain typed HttpClient (no Google SDK, like GoogleCalendarAdapter): Account
// Management lists the accounts, Business Information the locations of the first one, Place Actions the booking link. The
// quota of these APIs is zero until Google approves the access request, so every call can answer 429/403 until then —
// surfaced as GoogleBusinessApiException with the status, never swallowed. The endpoint shapes are from Google's reference
// and were NOT yet exercised against the live API (no quota) — see google-integrations-setup.md.
public sealed class GoogleBusinessProfileClient : IGoogleBusinessProfileClient
{
    private const string AccountsUrl = "https://mybusinessaccountmanagement.googleapis.com/v1/accounts";
    private const string LocationsHost = "https://mybusinessbusinessinformation.googleapis.com/v1";
    private const string PlaceActionsHost = "https://mybusinessplaceactions.googleapis.com/v1";
    private const string ReadMask = "name,title,storefrontAddress,phoneNumbers";
    private const string AppointmentLinkType = "APPOINTMENT";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;

    public GoogleBusinessProfileClient(HttpClient http) => _http = http;

    public async Task<GoogleBusinessLocation?> GetFirstLocationAsync(string accessToken, CancellationToken cancellationToken)
    {
        var accounts = await GetAsync<AccountsResponse>(accessToken, AccountsUrl, cancellationToken).ConfigureAwait(false);
        var account = accounts?.Accounts?.FirstOrDefault()?.Name;
        if (string.IsNullOrWhiteSpace(account))
            return null;

        var locations = await GetAsync<LocationsResponse>(
            accessToken, $"{LocationsHost}/{account}/locations?readMask={Uri.EscapeDataString(ReadMask)}&pageSize=1", cancellationToken).ConfigureAwait(false);
        var first = locations?.Locations?.FirstOrDefault();
        if (first?.Name is null)
            return null;

        var lines = first.StorefrontAddress?.AddressLines ?? [];
        return new GoogleBusinessLocation(
            first.Name,
            first.Title ?? string.Empty,
            lines.Count > 0 ? string.Join(", ", lines) : null,
            first.StorefrontAddress?.Locality,
            first.PhoneNumbers?.PrimaryPhone);
    }

    public async Task SetBookingLinkAsync(string accessToken, string locationName, Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{PlaceActionsHost}/{locationName}/placeActionLinks")
        {
            Content = JsonContent.Create(new PlaceActionLink(uri.AbsoluteUri, AppointmentLinkType), options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T?> GetAsync<T>(string accessToken, string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(SerializerOptions, cancellationToken).ConfigureAwait(false);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new GoogleBusinessApiException((int)response.StatusCode, body);
    }

    private sealed record PlaceActionLink(string Uri, string PlaceActionType);

    private sealed record AccountsResponse(List<AccountItem>? Accounts);

    private sealed record AccountItem(string? Name);

    private sealed record LocationsResponse(List<LocationItem>? Locations);

    private sealed record LocationItem(string? Name, string? Title, AddressItem? StorefrontAddress, PhoneItem? PhoneNumbers);

    private sealed record AddressItem(string? Locality, List<string>? AddressLines);

    private sealed record PhoneItem(string? PrimaryPhone);
}
