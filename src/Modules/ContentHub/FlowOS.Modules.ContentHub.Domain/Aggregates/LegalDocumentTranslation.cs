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

    /// <summary>
    /// «Що змінилося» (D32-K-L2, DEC-293): what this version changes against the one before it, in this locale. Null when none was written —
    /// the first version has nothing to compare with; a later one cannot be published without it (<see cref="LegalDocument.Publish"/>).
    /// </summary>
    public string? ChangeSummary { get; private set; }

    public const int ChangeSummaryMaxLength = 2000;

    private LegalDocumentTranslation() { }

    private LegalDocumentTranslation(LegalTranslationId id, LocaleCode locale, string title, LegalBody body, string? changeSummary)
    {
        Id = id;
        Locale = locale;
        Title = title;
        Body = body;
        ChangeSummary = changeSummary;
    }

    internal static LegalDocumentTranslation Create(LocaleCode locale, string title, LegalBody body, string? changeSummary = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("legal.title_required");

        return new LegalDocumentTranslation(LegalTranslationId.New(), locale, title.Trim(), body, NormalizeSummary(changeSummary));
    }

    internal void Replace(string title, LegalBody body, string? changeSummary = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new InvalidOperationException("legal.title_required");

        Title = title.Trim();
        Body = body;
        ChangeSummary = NormalizeSummary(changeSummary);
    }

    // Blank is «none written», not an empty plate; a summary longer than a plate can hold is refused rather than cut — a cut sentence on a legal page says something else.
    private static string? NormalizeSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            return null;

        var trimmed = summary.Trim();
        if (trimmed.Length > ChangeSummaryMaxLength)
            throw new InvalidOperationException("legal.change_summary_too_long");

        return trimmed;
    }
}
