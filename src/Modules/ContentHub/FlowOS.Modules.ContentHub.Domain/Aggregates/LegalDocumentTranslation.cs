// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

/// <summary>One locale's rendering of a <see cref="LegalDocument"/> version.</summary>
/// <remarks>
/// A child of the version, never a document in its own right — adding a translation is not a new
/// version, because the legal instrument has not changed, only the language it is readable in.
/// </remarks>
public sealed class LegalDocumentTranslation
{
    public LegalTranslationId Id { get; private set; }
    public LocaleCode Locale { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public LegalBody Body { get; private set; }

    private LegalDocumentTranslation() { }

    private LegalDocumentTranslation(LegalTranslationId id, LocaleCode locale, string title, LegalBody body)
    {
        Id = id;
        Locale = locale;
        Title = title;
        Body = body;
    }

    internal static LegalDocumentTranslation Create(LocaleCode locale, string title, LegalBody body)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("legal.title_required");

        return new LegalDocumentTranslation(LegalTranslationId.New(), locale, title.Trim(), body);
    }

    internal void Replace(string title, LegalBody body)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("legal.title_required");

        Title = title.Trim();
        Body = body;
    }
}
