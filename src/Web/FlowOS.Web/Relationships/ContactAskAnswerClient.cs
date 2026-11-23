// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// «Попросити контакти», the PERSON's side (DEC-422): the sheet «Запит контактів» in «Потребує дії» and the two answers. The person is the acting principal, passed by the page from the claim; the handlers check that the request
// is addressed to them and answer one code, relationships.contact_ask_not_found, for a missing request and for one addressed to someone else. NOT behind the release flag: a request already sent must stay answerable whatever the
// flag says now, and an unanswered row would otherwise stand in the person's list with nothing to do about it.
public interface IContactAskAnswerClient
{
    Task<ContactRequestSheet> GetSheetAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken);

    Task OpenAsync(PlatformActorId student, ContactRequestId requestId, bool phone, bool email, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId student, ContactRequestId requestId, CancellationToken cancellationToken);
}

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class ContactAskAnswerClient : IContactAskAnswerClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ContactAskAnswerClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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
