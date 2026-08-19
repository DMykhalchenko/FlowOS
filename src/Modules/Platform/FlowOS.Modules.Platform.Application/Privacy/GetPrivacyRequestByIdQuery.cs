// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public sealed record GetPrivacyRequestByIdQuery(PrivacyRequestId Id);

public sealed record PrivacyRequestStatusDto(string RequestType, string Status, DateTimeOffset RequestedAtUtc);

/// <summary>
/// #3855 — the status lookup behind the anonymous <c>/data-deletion?code=…</c> page.
///
/// It deliberately returns NO actor id, email, or any other identifying field: the caller is anonymous
/// and holds only a confirmation code, so anything returned here is readable by whoever has that code.
/// What a person needs to see is whether their request is recorded and where it stands — not who it
/// belongs to, which they already know.
/// </summary>
public sealed class GetPrivacyRequestByIdQueryHandler
{
    private readonly IPrivacyRequestRepository _repository;

    public GetPrivacyRequestByIdQueryHandler(IPrivacyRequestRepository repository) => _repository = repository;

    public async Task<PrivacyRequestStatusDto?> HandleAsync(
        GetPrivacyRequestByIdQuery query, CancellationToken cancellationToken)
    {
        var request = await _repository.FindByIdAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return request is null
            ? null
            : new PrivacyRequestStatusDto(
                request.RequestType.ToString(), request.Status.ToString(), request.RequestedAtUtc);
    }
}
