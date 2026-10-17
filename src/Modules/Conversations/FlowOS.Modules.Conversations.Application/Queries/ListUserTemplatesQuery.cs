// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>One template as the picker shows it. `Substitutions` are the keys its body carries, so the screen can say what it will fill.</summary>
public sealed record UserTemplateView(UserMessageTemplateId Id, string Title, string Body, IReadOnlyList<string> Substitutions, DateTimeOffset UpdatedAt);

/// <summary>The templates of `Owner`, for a person who may act as it (a space's are what the owner and the administrators see, D24-I4).</summary>
public sealed record ListUserTemplatesQuery(PlatformActorId Reader, ConversationParty Owner);

public sealed class ListUserTemplatesHandler
{
    private readonly IUserMessageTemplateRepository _templates;
    private readonly PartyAccess _access;

    public ListUserTemplatesHandler(IUserMessageTemplateRepository templates, PartyAccess access)
    {
        _templates = templates;
        _access = access;
    }

    public async Task<IReadOnlyList<UserTemplateView>> HandleAsync(ListUserTemplatesQuery query, CancellationToken cancellationToken)
    {
        await _access.EnsureMayActAsAsync(query.Reader, query.Owner, cancellationToken).ConfigureAwait(false);

        var templates = await _templates.ListAsync(query.Owner, cancellationToken).ConfigureAwait(false);
        return
        [
            .. templates.Select(t => new UserTemplateView(
                t.Id, t.Title, t.Body, TemplateBody.FromStored(t.Body).Substitutions, t.UpdatedAt)),
        ];
    }
}
