// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>
/// A person (or the owner or an administrator, for a space) creates a template for `Owner` (D24-C3, DEC-363). Whether the person may act
/// as the owner is asked FIRST (<see cref="PartyAccess"/>), before anything about the owner's templates is looked up.
/// </summary>
public sealed record CreateUserTemplateCommand(PlatformActorId Author, ConversationParty Owner, string? Title, string? Body);

public sealed class CreateUserTemplateHandler
{
    private readonly IUserMessageTemplateRepository _templates;
    private readonly PartyAccess _access;
    private readonly TimeProvider _time;

    public CreateUserTemplateHandler(IUserMessageTemplateRepository templates, PartyAccess access, TimeProvider time)
    {
        _templates = templates;
        _access = access;
        _time = time;
    }

    public async Task<UserMessageTemplateId> HandleAsync(CreateUserTemplateCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Author, command.Owner, cancellationToken).ConfigureAwait(false);

        // The aggregate validates the text and the title; the owner-wide rules (a limit, a unique title) are the owner's, not one template's.
        var template = UserMessageTemplate.Create(command.Owner, command.Title, command.Body, _time.GetUtcNow());

        if (await _templates.CountAsync(command.Owner, cancellationToken).ConfigureAwait(false) >= UserMessageTemplate.MaxPerOwner)
            throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateLimitReached);

        if (await _templates.TitleTakenAsync(command.Owner, template.TitleKey, null, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateTitleTaken);

        await _templates.AddAsync(template, cancellationToken).ConfigureAwait(false);
        try
        {
            await _templates.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TemplateTitleAlreadyTakenException)
        {
            throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateTitleTaken);
        }

        return template.Id;
    }
}
