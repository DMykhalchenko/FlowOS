// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Student;

namespace FlowOS.ClientHttp;

// ITrustReflectionClient over /api/me/reflections (#13864). Who answers is the token's person, so `selfActor` is not sent.
public sealed class HttpTrustReflectionClient(HttpClient http) : ITrustReflectionClient
{
    // The server's word for a signal it already holds.
    private const string AlreadyAnswered = "already_answered";

    public async Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Address(occurrenceId));
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        var question = await ReadAsync<TrustReflectionViewModel>(response, cancellationToken).ConfigureAwait(false);
        return question with { Edges = [.. question.Edges.Select(Whole)] };
    }

    public async Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync(Address(occurrenceId, "/presence"), null, cancellationToken).ConfigureAwait(false);
        return (await ReadAsync<PresenceAnswer>(response, cancellationToken).ConfigureAwait(false)).Outcome;
    }

    // A signal is stored once and never changed. When the answer to the first attempt was lost, the second one is refused as given already: what the person asked for is done.
    public async Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(Address(occurrenceId, "/signals"), new { subject, edgeKind, sentiment }, FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return;

        var refusal = await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
        if (refusal is not FirstPartyApiException { Error: AlreadyAnswered })
            throw refusal;
    }

    public async Task FinishAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync(Address(occurrenceId, "/finish"), null, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ClassCreditView> GetCreditAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(Address(occurrenceId, "/credit"), cancellationToken).ConfigureAwait(false);
        return await ReadAsync<ClassCreditView>(response, cancellationToken).ConfigureAwait(false);
    }

    private static string Address(Guid occurrenceId, string part = "") => $"/api/me/reflections/{occurrenceId}{part}";

    // The picture is the server's own path, and the page that shows it here is not the server's.
    private ReflectionEdgeView Whole(ReflectionEdgeView edge) =>
        edge.PhotoSrc is { } photo && http.BaseAddress is { } host ? edge with { PhotoSrc = new Uri(host, photo).AbsoluteUri } : edge;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The server answered with nothing.");
    }

    private sealed record PresenceAnswer(ConfirmPresenceOutcome Outcome);
}
