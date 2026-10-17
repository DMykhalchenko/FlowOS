// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

public sealed record DeleteUserTemplateCommand(PlatformActorId Author, ConversationParty Owner, UserMessageTemplateId Id);

public sealed class DeleteUserTemplateHandler
{
    private readonly IUserMessageTemplateRepository _templates;
    private readonly PartyAccess _access;

    public DeleteUserTemplateHandler(IUserMessageTemplateRepository templates, PartyAccess access)
    {
        _templates = templates;
        _access = access;
    }

    public async Task HandleAsync(DeleteUserTemplateCommand command, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(command.Author, command.Owner, cancellationToken).ConfigureAwait(false);

        var template = await _templates.FindAsync(command.Id, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Conversations.TemplateNotFound);

        _templates.Remove(template);
        await _templates.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
