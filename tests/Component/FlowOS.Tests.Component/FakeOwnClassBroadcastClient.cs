// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Conversations;

namespace FlowOS.Tests.Component;

// «Розсилка» of a class that has no studio — a test sets the answer; the default is NotFound, which is what anyone but the owner gets.
internal sealed class FakeOwnClassBroadcastClient(int recipients = 0) : IOwnClassBroadcastClient
{
    public int Previews { get; private set; }
    public List<string?> Sent { get; } = [];

    public Task<ConversationsResult<BookedRecipientsView>> PreviewAsync(Guid actorId, Guid slotId, CancellationToken cancellationToken)
    {
        Previews++;
        return Task.FromResult(recipients == 0
            ? ConversationsResult<BookedRecipientsView>.NotFound()
            : ConversationsResult<BookedRecipientsView>.Success(
                new BookedRecipientsView(recipients, 0, [.. Enumerable.Range(0, recipients).Select(i => new BookedRecipient(Guid.NewGuid(), $"Person {i}"))])));
    }

    public Task<ConversationsResult<SendToBookedOutcome>> SendAsync(Guid actorId, Guid slotId, string? text, CancellationToken cancellationToken)
    {
        Sent.Add(text);
        return Task.FromResult(ConversationsResult<SendToBookedOutcome>.Success(new SendToBookedOutcome(recipients, 0, [])));
    }
}
