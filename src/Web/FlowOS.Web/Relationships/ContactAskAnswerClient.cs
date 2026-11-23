// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Presentation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// «Попросити контакти», the PERSON's side (DEC-422): the sheet «Запит контактів» in «Потребує дії» and the two answers. The person is the acting principal, passed by the page from the claim; the handlers check that the request
// is addressed to them and answer one code, relationships.contact_ask_not_found, for a missing request and for one addressed to someone else. NOT behind the release flag: a request already sent must stay answerable whatever the
// flag says now, and an unanswered row would otherwise stand in the person's list with nothing to do about it.
// The sheet with what the Web layer resolves for it: who asks (a space's name or a teacher's), and the person's own phone read back masked and whether they have an e-mail — the two switches the board draws.
public sealed record ContactAskView(ContactRequestSheet Sheet, string AskerName, string? MaskedPhone, bool HasEmail)
{
    public bool IsTeacher => Sheet.Asker.Kind == ContactAskerKind.Teacher;
}

public interface IContactAskAnswerClient
{
    Task<ContactAskView> GetViewAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken);

    Task<ContactRequestSheet> GetSheetAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken);

    Task OpenAsync(PlatformActorId student, ContactRequestId requestId, bool phone, bool email, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class ContactAskAnswerClient : IContactAskAnswerClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContactAskAnswerClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ContactAskView> GetViewAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken)
    {
        var sheet = await GetSheetAsync(student, requestId, cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var name = await AskerNameAsync(scope.ServiceProvider, sheet.Asker, cancellationToken).ConfigureAwait(false);
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(student.Value.ToString()).ConfigureAwait(false);
        return new ContactAskView(sheet, name, string.IsNullOrWhiteSpace(user?.PhoneNumber) ? null : PhoneMask.Of(user.PhoneNumber), !string.IsNullOrWhiteSpace(user?.Email));
    }

    // A space is named by its tenant, a teacher by the name of their profile; a name that cannot be read is an empty one and the sheet words it without a name.
    internal static async Task<string> AskerNameAsync(IServiceProvider services, ContactAskerRef asker, CancellationToken cancellationToken)
    {
        if (asker.Kind == ContactAskerKind.Space)
            return (await services.GetRequiredService<ITenantRepository>().FindAsync(new TenantId(asker.Id), cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;

        return (await services.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(new PlatformActorId(asker.Id), cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
    }

    public async Task<ContactRequestSheet> GetSheetAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetContactRequestForStudentHandler>()
            .HandleAsync(new GetContactRequestForStudentQuery(requestId, student), cancellationToken).ConfigureAwait(false);
    }

    public async Task OpenAsync(PlatformActorId student, ContactRequestId requestId, bool phone, bool email, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OpenContactRequestHandler>()
            .HandleAsync(new OpenContactRequestCommand(requestId, student, phone, email), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeclineContactRequestHandler>()
            .HandleAsync(new DeclineContactRequestCommand(requestId, student), cancellationToken).ConfigureAwait(false);
    }
}
