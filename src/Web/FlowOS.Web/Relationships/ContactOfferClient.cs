// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Presentation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// The sheet «Викладачі не бачать ваших контактів» (DEC-422 item 7, D52-V4, D52-X7b; board ContactOpenOnce): the teachers who WOULD see the contact, the person's phone read back masked, and whether they have an e-mail — the two switches
// the board draws. Pending is false for a person who was never offered or has answered already, and the sheet then says the offer is gone.
public sealed record ContactOfferView(bool Pending, IReadOnlyList<string> TeacherNames, string? MaskedPhone, bool HasEmail);

public interface IContactOfferClient
{
    Task<ContactOfferView> GetViewAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task ShowAsync(PlatformActorId person, bool phone, bool email, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId person, CancellationToken cancellationToken);
}

// NOT behind the release flag: an offer already made must stay answerable whatever the flag says now (the same rule as the answers to an ask), or its row would stand in the person's list with nothing to do about it.
// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves what it needs from a fresh DI child scope. The person is the acting principal, passed by the page from the claim; the handlers act on their own profile only.
public sealed class ContactOfferClient : IContactOfferClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContactOfferClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ContactOfferView> GetViewAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var state = await sp.GetRequiredService<ContactOfferHandlers>().GetStateAsync(new GetContactOfferStateQuery(person), cancellationToken).ConfigureAwait(false);
        if (state != ContactOfferState.Pending)
            return new ContactOfferView(false, [], null, false);

        var teachers = await sp.GetRequiredService<GetTeachersWithOpenChannelForStudentHandler>()
            .HandleAsync(new GetTeachersWithOpenChannelForStudentQuery(person), cancellationToken).ConfigureAwait(false);
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var names = new List<string>();
        foreach (var teacher in teachers)
        {
            var name = (await practitioners.GetOwnProfileAsync(teacher, cancellationToken).ConfigureAwait(false))?.DisplayName;
            if (!string.IsNullOrWhiteSpace(name))
                names.Add(name);
        }

        var user = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(person.Value.ToString()).ConfigureAwait(false);
        return new ContactOfferView(true, names, string.IsNullOrWhiteSpace(user?.PhoneNumber) ? null : PhoneMask.Of(user.PhoneNumber), !string.IsNullOrWhiteSpace(user?.Email));
    }

    public async Task ShowAsync(PlatformActorId person, bool phone, bool email, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ContactOfferHandlers>()
            .AcceptAsync(new AcceptContactOfferCommand(person, phone, email), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ContactOfferHandlers>()
            .DeclineAsync(new DeclineContactOfferCommand(person), cancellationToken).ConfigureAwait(false);
    }
}
