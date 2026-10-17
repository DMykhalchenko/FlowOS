// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// The text of a user template (D24-C3): what a message may be (<see cref="MessageText"/> — trimmed, not empty, within its limits, so a
/// draft can always be sent as it stands) plus the substitutions it carries. A substitution is <c>{{key}}</c> with a key from
/// <see cref="TemplateSubstitution"/>; an unknown key is refused (<c>conversations.template_substitution_unknown</c>).
/// </summary>
public readonly partial record struct TemplateBody
{
    private TemplateBody(string value) => Value = value;

    public string Value { get; }

    // `{{ key }}` — letters, digits and underscores, spaces inside the braces allowed. Anything else between double braces is not a
    // substitution at all and stays plain text.
    [GeneratedRegex(@"\{\{\s*(?<key>[A-Za-z0-9_]+)\s*\}\}")]
    private static partial Regex Token();

    public static TemplateBody Create(string? raw)
    {
        // The same rule as a message: a draft that could not be sent is not a draft.
        var text = MessageText.Create(raw).Value;

        foreach (Match match in Token().Matches(text))
        {
            if (!TemplateSubstitution.IsKnown(match.Groups["key"].Value))
                throw new InvalidOperationException("conversations.template_substitution_unknown");
        }

        return new TemplateBody(text);
    }

    /// <summary>
    /// A body read back from storage: NOT validated again. What was saved was valid when it was saved; the list of substitutions may have
    /// changed since, and a template a person wrote must never become unreadable — the picker would break for everyone who used it — because a
    /// key left the list. An unknown token in a stored body is simply left as written when it is filled.
    /// </summary>
    public static TemplateBody FromStored(string stored) => new(stored);

    /// <summary>The substitution keys the body uses, in order of first use.</summary>
    public IReadOnlyList<string> Substitutions =>
        [.. Token().Matches(Value).Select(m => m.Groups["key"].Value).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The body with each substitution the context knows put in. One the context does not know is LEFT AS WRITTEN — a draft is edited
    /// before it is sent, and a visible <c>{{class}}</c> is a prompt to the person, where a silent gap would be an error nobody sees.
    /// </summary>
    public string Fill(IReadOnlyDictionary<string, string> values) =>
        Token().Replace(Value, m => values.TryGetValue(m.Groups["key"].Value, out var filled) ? filled : m.Value);

    public override string ToString() => Value;
}
