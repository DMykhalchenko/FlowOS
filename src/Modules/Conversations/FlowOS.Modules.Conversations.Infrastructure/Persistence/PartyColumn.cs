// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

/// <summary>
/// A party stored as ONE column, <c>Kind:Id</c> (<c>Person:3f2c…</c>, <c>Space:9a1e…</c>). Not a complex property, as Leasing and
/// Payments do for their owners: EF cannot index the members of a complex property, and the rule «one conversation per unordered
/// pair» must be a UNIQUE INDEX the model snapshot can see — otherwise it would live only in a hand-written migration that the
/// next <c>migrations add</c> neither manages nor protects. No other module joins on this column, so nothing is lost.
/// </summary>
internal static class PartyColumn
{
    public const int MaxLength = 48;

    public static readonly ValueConverter<ConversationParty, string> Converter = new(
        party => Format(party),
        text => Parse(text));

    public static string Format(ConversationParty party) => $"{party.Kind}:{party.Id:D}";

    public static ConversationParty Parse(string text)
    {
        var separator = text.IndexOf(':');
        return new ConversationParty(
            Enum.Parse<ConversationPartyKind>(text[..separator]),
            Guid.Parse(text[(separator + 1)..]));
    }
}
