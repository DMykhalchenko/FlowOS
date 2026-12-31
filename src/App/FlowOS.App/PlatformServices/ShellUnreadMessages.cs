// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.Web.Conversations;

namespace FlowOS.App.PlatformServices;

// How many conversations have something unread, for the envelope of the head (#13892).
internal sealed class ShellUnreadMessages(IConversationsClient conversations, IShellIdentity identity) : ShellCount(identity)
{
    protected override async Task<int?> AskAsync(Guid actor, CancellationToken cancellationToken) =>
        await conversations.UnreadAsync(actor, [], cancellationToken).ConfigureAwait(false) is { Kind: ConversationsResultKind.Success, Value: var count } ? count : null;
}
