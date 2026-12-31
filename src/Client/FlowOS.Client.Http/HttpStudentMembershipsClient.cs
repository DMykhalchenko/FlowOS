// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;

namespace FlowOS.ClientHttp;

// IStudentMembershipsClient over /api/me/memberships (#13905). The person is the token's, so the id is not sent.
public sealed class HttpStudentMembershipsClient(HttpClient http) : IStudentMembershipsClient
{
    private const string Root = "/api/me/memberships";

    public Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<StudentMembershipView>>(HttpMethod.Get, Root, null, cancellationToken);

    public Task<StudentMembershipDetail> GetDetailAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken) =>
        AskAsync<StudentMembershipDetail>(HttpMethod.Get, $"{Root}/{membershipId}", null, cancellationToken);

    public async Task<string> CreateInviteAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken) =>
        (await AskAsync<Invite>(HttpMethod.Post, $"{Root}/{membershipId}/invites", null, cancellationToken).ConfigureAwait(false)).Code;

    public Task AddChildAsync(PlatformActorId actorId, Guid membershipId, string name, CancellationToken cancellationToken) =>
        TellAsync(HttpMethod.Post, $"{Root}/{membershipId}/children", new { name }, cancellationToken);

    public Task RemoveMemberAsync(PlatformActorId actorId, Guid membershipId, Guid? memberClientId, CancellationToken cancellationToken) =>
        memberClientId is { } member
            ? TellAsync(HttpMethod.Delete, $"{Root}/{membershipId}/members/{member}", null, cancellationToken)
            : TellAsync(HttpMethod.Post, $"{Root}/{membershipId}/leave", null, cancellationToken);

    // The app reads it with the class itself (IBookedClassClient), so there is no address of its own.
    public Task<BookedMembershipView?> GetBookedAsync(PlatformActorId actorId, Guid bookingId, Guid? tenantId, DateTimeOffset classStartUtc, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The membership a class is booked on comes with the class.");

    private async Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }

    private async Task TellAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options);
        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private sealed record Invite(string Code);
}
