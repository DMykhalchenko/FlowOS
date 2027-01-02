// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Commands;

/// <summary>A person deleted their account (D38-D1): what Conversations holds of them goes (D24-Q7).</summary>
public sealed record ErasePersonCommand(PlatformActorId Person);

/// <summary>
/// Erasing a participant erases ONLY their part (D24-Q7): the texts of the messages written on their own behalf are removed, their own templates are deleted, the
/// counterpart's messages stay with the counterpart, and every thread the person was in becomes read-only. Both steps are idempotent
/// — the account-deletion event is delivered at least once and a crash can land between them — and the texts go FIRST, so that a
/// half-finished erasure has already removed the data and only the lock on the thread is left to finish.
/// </summary>
public sealed class ErasePersonHandler
{
    private const int PageSize = 100;

    private readonly IConversationRepository _conversations;
    private readonly IUserMessageTemplateRepository _templates;
    private readonly ITeamConversationRepository? _teamChats;
    private readonly ITeamChatSettingRepository? _teamSettings;

    // The team chat stores are optional so a host that registers none (and every earlier caller) keeps today's erasure; the real host registers them (DEC-397).
    public ErasePersonHandler(
        IConversationRepository conversations, IUserMessageTemplateRepository templates, ITeamConversationRepository? teamChats = null, ITeamChatSettingRepository? teamSettings = null)
    {
        _conversations = conversations;
        _templates = templates;
        _teamChats = teamChats;
        _teamSettings = teamSettings;
    }

    public async Task HandleAsync(ErasePersonCommand command, CancellationToken cancellationToken)
    {
        var party = ConversationParty.Person(command.Person);

        await _conversations.RedactMessagesOnBehalfOfAsync(party, cancellationToken).ConfigureAwait(false);

        // The complaints they sent (#14135): the words stood in their support thread and are redacted with it.
        await _conversations.RemoveReportsByAsync(command.Person, cancellationToken).ConfigureAwait(false);

        // The team chats of every space (DEC-397): their words there are redacted — the thread stays for the others, with a name that no longer has a person — and their read marks go.
        if (_teamChats is not null)
        {
            await _teamChats.RedactMessagesByAuthorAsync(command.Person, cancellationToken).ConfigureAwait(false);
            await _teamChats.RemoveReadMarksOfAsync(command.Person, cancellationToken).ConfigureAwait(false);
            await _teamChats.ClearMentionsOfAsync(command.Person, cancellationToken).ConfigureAwait(false);
        }

        // How the team chats notify the person is their own choice and goes with the account (DEC-397 item 6).
        if (_teamSettings is not null)
            await _teamSettings.RemoveOfAsync(command.Person, cancellationToken).ConfigureAwait(false);

        // The templates the person kept are theirs and go with the account (DEC-363). A space's templates are the space's and stay.
        await _templates.RemoveAllOfAsync(party, cancellationToken).ConfigureAwait(false);

        // Every thread the person was a party of. The pages are read before they are changed, and the change does not reorder them
        // (the order is by last activity), so walking by offset is safe.
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _conversations
                .ListForParticipantAsync(party, skip, PageSize, cancellationToken)
                .ConfigureAwait(false);
            foreach (var conversation in page)
                conversation.MarkParticipantErased(party);
            if (page.Count < PageSize)
                break;
        }

        await _conversations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
