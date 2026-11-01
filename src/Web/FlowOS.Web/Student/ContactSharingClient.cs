// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Student;

// DEC-391 — the «Показувати викладачам» switches beside the phone and the e-mail in «Безпека». HasProfile is false for a
// person who has never been a student: there is nobody to show anything to, so the screen draws no switch.
public sealed record ContactSharingDto(bool HasProfile, bool Phone, bool Email);

public interface IContactSharingClient
{
    Task<ContactSharingDto> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SetAsync(PlatformActorId actorId, TeacherContactDisclosureKind channel, bool shared, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class ContactSharingClient : IContactSharingClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContactSharingClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ContactSharingDto> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
        return profile is null
            ? new ContactSharingDto(false, false, false)
            : new ContactSharingDto(true, profile.ShareContactPhone, profile.ShareContactEmail);
    }

    public async Task SetAsync(PlatformActorId actorId, TeacherContactDisclosureKind channel, bool shared, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetStudentContactSharingHandler>()
            .HandleAsync(new SetStudentContactSharingCommand(actorId, channel, shared), cancellationToken).ConfigureAwait(false);
    }
}
