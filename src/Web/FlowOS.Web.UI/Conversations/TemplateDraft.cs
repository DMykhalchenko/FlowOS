// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Web.Conversations;

/// <summary>
/// A chosen template becomes a DRAFT (D24-C3): its body with the substitutions the context knows put in, to be edited before it is sent. What the
/// context does not know stays as written — a visible <c>{{class}}</c> in a thread about no class prompts the person; nothing is guessed.
/// </summary>
public static class TemplateDraft
{
    /// <param name="body">The stored body of the template.</param>
    /// <param name="recipientName">The person written to (the counterpart's name in a thread); null when there is none or it has none.</param>
    /// <param name="spaceName">The space written for; null when the person writes as themselves.</param>
    /// <param name="card">The class the thread is about (the newest class card the reader may see); null when there is none.</param>
    /// <param name="when">How a class's start is written (the studio's clock, the reader's culture).</param>
    public static string Fill(string body, string? recipientName, string? spaceName, ClassCard? card, Func<DateTimeOffset, string> when)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(recipientName))
            values[TemplateSubstitution.Name] = recipientName;
        if (!string.IsNullOrWhiteSpace(spaceName))
            values[TemplateSubstitution.Space] = spaceName;
        if (card is not null)
        {
            values[TemplateSubstitution.Class] = card.Title;
            if (card.StartUtc is { } start)
                values[TemplateSubstitution.Time] = when(start);
        }

        return TemplateBody.FromStored(body).Fill(values);
    }
}
