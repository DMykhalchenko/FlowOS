// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>The Markdown body of one locale's rendering of a legal document version.</summary>
/// <remarks>
/// Deliberately NOT <see cref="RichTextPayload"/>, whose 50 000-character cap is sized for a marketing
/// text block. A full Terms of Service plus Privacy Policy in Ukrainian can plausibly exceed that, and
/// the failure would be a throw at publish time traced back to a constant chosen for something else.
/// Separate cap, separate reason to change.
/// </remarks>
public readonly record struct LegalBody
{
    public const int MaxLength = 200_000;

    public string Markdown { get; }

    public LegalBody(string markdown)
    {
        var text = markdown ?? string.Empty;
        if (text.Length > MaxLength)
            throw new InvalidOperationException("legal.body_too_long");
        Markdown = text;
    }

    public override string ToString() => Markdown;
}
