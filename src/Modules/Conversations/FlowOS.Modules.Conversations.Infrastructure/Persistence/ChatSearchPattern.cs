// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

/// <summary>The ILIKE pattern of «contains this text»: the person's text is a literal, so the characters LIKE gives a meaning are escaped with the escape character of the query.</summary>
internal static class ChatSearchPattern
{
    public static string Contains(string text) =>
        "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
}
