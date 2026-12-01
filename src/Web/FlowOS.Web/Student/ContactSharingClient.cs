// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Student;

// DEC-391 — the «Показувати викладачам» switches beside the phone and the e-mail in «Безпека». HasProfile is false for a
// person who has never been a student: there is nobody to show anything to, so the screen draws no switch.
// D52-X7b: Phone and Email are what TEACHERS see; PhoneWithSpaces and EmailWithSpaces what SPACES see — two switches per channel, because one for both audiences showed «on» while teachers could not see the contact. SpacesSwitches says whether the spaces' switches are drawn at all (Release.Account.SpaceContactSharing).
public sealed record ContactSharingDto(bool HasProfile, bool Phone, bool Email, bool PhoneWithSpaces = false, bool EmailWithSpaces = false, bool SpacesSwitches = false);

public interface IContactSharingClient
{
    Task<ContactSharingDto> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SetAsync(PlatformActorId actorId, TeacherContactDisclosureKind channel, ContactAudience audience, bool shared, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class ContactSharingClient : IContactSharingClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _release;

    public ContactSharingClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate release)
    {
        _scopeFactory = scopeFactory;
        _release = release;
    }

    // With the flag off nothing about the spaces is read or written: the teachers' switch is the only one.
    private bool WithSpaces => _release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing);

    public async Task<ContactSharingDto> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
        return profile is null
            ? new ContactSharingDto(false, false, false)
            : new ContactSharingDto(true, profile.ShareContactPhone, profile.ShareContactEmail, profile.ShareContactPhoneWithSpaces, profile.ShareContactEmailWithSpaces, WithSpaces);
    }

    public async Task SetAsync(PlatformActorId actorId, TeacherContactDisclosureKind channel, ContactAudience audience, bool shared, CancellationToken cancellationToken)
    {
        if (audience == ContactAudience.Spaces && !WithSpaces)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetStudentContactSharingHandler>()
            .HandleAsync(new SetStudentContactSharingCommand(actorId, channel, shared, audience), cancellationToken).ConfigureAwait(false);
    }
}
