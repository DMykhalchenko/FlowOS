// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// Reads the optional context of <c>MessageSent</c> out of an outbox row. The value object throws on a malformed kind, which is right
/// when a sender builds one; but a consumer in the drain reads a payload it did not write, and a row it cannot read is retried and then
/// poisoned. A context that is not valid there is no context: the event still reaches its consumers, without the card.
/// </summary>
public sealed class MessageContextJsonConverter : JsonConverter<MessageContext?>
{
    public override MessageContext? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        string? kind = null;
        var id = Guid.Empty;
        foreach (var property in root.EnumerateObject())
        {
            if (property.NameEquals(nameof(MessageContext.Kind)) && property.Value.ValueKind == JsonValueKind.String)
                kind = property.Value.GetString();
            else if (property.NameEquals(nameof(MessageContext.Id)) && property.Value.ValueKind == JsonValueKind.String)
                _ = property.Value.TryGetGuid(out id);
        }

        return MessageContext.TryCreate(kind, id, out var context) ? context : null;
    }

    public override void Write(Utf8JsonWriter writer, MessageContext? value, JsonSerializerOptions options)
    {
        if (value is not { } context)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString(nameof(MessageContext.Kind), context.Kind);
        writer.WriteString(nameof(MessageContext.Id), context.Id);
        writer.WriteEndObject();
    }
}
