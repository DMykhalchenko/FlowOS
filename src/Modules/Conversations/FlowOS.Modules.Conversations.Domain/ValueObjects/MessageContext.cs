// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// What a message is about, as a reference the sender attaches (D24-C1, D24-Q3): a <see cref="Kind"/> and an <see cref="Id"/>, nothing
/// more. Conversations stores it and never resolves it — it references only the kernel and does not know classes, so the card the
/// conversation screen draws is Web's to build from the id. The kind is a lower-case slug ("class" is the first); an unknown kind is
/// not this module's to reject, a malformed one is.
/// </summary>
public readonly record struct MessageContext
{
    public const int MaxKindLength = 32;

    [JsonConstructor]
    public MessageContext(string kind, Guid id)
    {
        if (!IsSlug(kind) || id == Guid.Empty)
            throw new InvalidOperationException("conversations.context_invalid");

        Kind = kind;
        Id = id;
    }

    public string Kind { get; }
    public Guid Id { get; }

    // A letter first, then lower-case letters, digits and underscores: the kind is persisted and logged, so it stays a plain token.
    private static bool IsSlug(string? kind) =>
        !string.IsNullOrEmpty(kind)
        && kind.Length <= MaxKindLength
        && kind[0] is >= 'a' and <= 'z'
        && kind.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
}
