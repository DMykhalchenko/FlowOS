// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Events;

/// <summary>
/// A message was stored. It names the people it is about and **never carries the body**: a consumer that needs the text
/// reads it through the ordinary query, where the rights are checked in one place (ADR-0026 item 2). The reference the sender
/// attached (D24-C1, a kind and an id) rides along — it is not text, and an event written before the field existed reads it as
/// null. So does the kind (D52-X60): an event written before it reads as <see cref="MessageKind.Regular"/>, and a consumer that rings or
/// pushes skips a welcome. It implements
/// <see cref="ICarriesPersonalData"/> because it names a person, like <c>WaitlistPromoted</c> does.
/// </summary>
public sealed record MessageSent(
    ConversationId ConversationId,
    MessageId MessageId,
    PlatformActorId Author,
    ConversationParty OnBehalfOf,
    ConversationParty Recipient,
    DateTimeOffset OccurredAtUtc,
    [property: JsonConverter(typeof(MessageContextJsonConverter))] MessageContext? Context = null,
    MessageKind Kind = MessageKind.Regular) : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer)
    {
        writer.About(PersonalDataSubject.Actor(Author), "conversations.message")
              .Field("conversation_id", ConversationId.Value.ToString())
              .Field("message_id", MessageId.Value.ToString())
              .Field("occurred_at", OccurredAtUtc);

        if (Context is { } context)
        {
            writer.About(PersonalDataSubject.Actor(Author), "conversations.message")
                  .Field("context_kind", context.Kind)
                  .Field("context_id", context.Id.ToString());
        }

        if (Recipient.IsPerson)
        {
            writer.About(PersonalDataSubject.Actor(new PlatformActorId(Recipient.Id)), "conversations.message")
                  .Field("conversation_id", ConversationId.Value.ToString())
                  .Field("message_id", MessageId.Value.ToString())
                  .Field("occurred_at", OccurredAtUtc);
        }
    }
}
