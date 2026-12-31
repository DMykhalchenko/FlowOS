// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Payments;

namespace FlowOS.ClientHttp;

// IStudentPaymentHistoryClient over /api/me/payments (#13903). The API answers for the person of the token, so the person the interface takes is not sent.
public sealed class HttpStudentPaymentHistoryClient(HttpClient http) : IStudentPaymentHistoryClient
{
    public async Task<StudentPaymentHistoryPage> GetAsync(PlatformActorId person, DateOnly? beforeMonth, CancellationToken cancellationToken)
    {
        var path = beforeMonth is { } before ? "/api/me/payments?before=" + before.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "/api/me/payments";
        using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<StudentPaymentHistoryPage>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("/api/me/payments answered with nothing.");
    }
}
