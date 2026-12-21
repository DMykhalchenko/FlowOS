// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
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
