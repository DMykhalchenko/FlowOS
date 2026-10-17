// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

public sealed record UpdateUserTemplateCommand(PlatformActorId Author, ConversationParty Owner, UserMessageTemplateId Id, string? Title, string? Body);

public sealed class UpdateUserTemplateHandler
{
    private readonly IUserMessageTemplateRepository _templates;
    private readonly PartyAccess _access;
    private readonly TimeProvider _time;

    public UpdateUserTemplateHandler(IUserMessageTemplateRepository templates, PartyAccess access, TimeProvider time)
    {
        _templates = templates;
        _access = access;
        _time = time;
    }

    public async Task HandleAsync(UpdateUserTemplateCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Author, command.Owner, cancellationToken).ConfigureAwait(false);

        // «Not found» and «somebody else's» are one answer: the template is looked up BY OWNER.
        var template = await _templates.FindAsync(command.Id, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateNotFound);

        template.Edit(command.Title, command.Body, _time.GetUtcNow());

        if (await _templates.TitleTakenAsync(command.Owner, template.TitleKey, template.Id, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateTitleTaken);

        try
        {
            await _templates.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TemplateTitleAlreadyTakenException)
        {
            throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateTitleTaken);
        }
    }
}
