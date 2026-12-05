// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// Everything the shell needs, already resolved. The renderer decides no policy — which mood, whether a
/// destination exists, whether the category permits an opt-out — all of that is settled by
/// <see cref="EmailLetterComposer"/> before this record is built.
/// </summary>
/// <param name="Language">`uk` or `en`, for `&lt;html lang&gt;`. A screen reader pronouncing Ukrainian
/// prose as English is the failure mode this prevents.</param>
/// <param name="Eyebrow">The mood's ONE word, already localized. Mood is carried by a word as well as an
/// ink and never by colour alone — which matters more here than in the app, because a forced-inversion
/// client will change the ink and cannot change the word.</param>
/// <param name="Preheader">The inbox preview line. Hidden from the rendered letter; without it the preview
/// is filled with whatever text comes first, which here is the wordmark's alt text.</param>
/// <param name="Title">The document title. The message's own Subject — which for every letter but the
/// digest is the same string as <paramref name="Headline"/>.</param>
/// <param name="Headline">The resolved Subject, verbatim — never a second copy written for the letter.</param>
/// <param name="Prose">The resolved Body, verbatim, already split into paragraphs and lines.</param>
/// <param name="Facts">Label/value rows. Empty renders no block at all, never an empty one.</param>
/// <param name="CallToAction">Null when the mood forbids one OR no destination resolved. Omitted, never
/// rendered disabled and never pointed at the front door — a button to the front door costs the reader a
/// click to discover the letter could not tell them where to go.</param>
/// <param name="DigestEntries">Empty for every ordinary letter. A digest is a CONTAINER, not a seventh
/// mood: its own headline, then N entries reduced to eyebrow + subject + body.</param>
/// <param name="Postscript">One quiet line above the footer: КЛЮЧ's security note, ВІДМОВА's reply note.</param>
/// <param name="FooterIdentity">Who sent it — taken from the configured From address so the footer cannot
/// contradict the envelope.</param>
/// <param name="FooterReason">Why this letter arrived.</param>
/// <param name="FooterRequisites">The operator's requisites and address, one line each, from the ONE source the
/// /contacts and /pricing pages read (<c>PricingCatalogueOptions.Merchant</c>, DEC-327). A value that is not
/// configured is left out — never a placeholder: an empty requisite on a letter reads as a missing legal entity.</param>
/// <param name="PrivacyPolicy">The privacy-policy link of the footer (D42-E1). Every letter carries it, the
/// transactional ones too.</param>
/// <param name="OptOut">The preference link, present ONLY where the category permits one. A transactional
/// letter carries none and must not fabricate one.</param>
internal sealed record EmailLetterContent(
    EmailLetterMood Mood,
    string Language,
    string Eyebrow,
    string Preheader,
    string Title,
    string Headline,
    IReadOnlyList<EmailLetterParagraph> Prose,
    IReadOnlyList<EmailLetterFactRow> Facts,
    IReadOnlyList<EmailLetterDigestEntry> DigestEntries,
    EmailLetterLink? CallToAction,
    string? Postscript,
    string WordmarkLightUrl,
    string WordmarkDarkUrl,
    string FooterIdentity,
    string FooterReason,
    IReadOnlyList<string> FooterRequisites,
    EmailLetterLink PrivacyPolicy,
    EmailLetterLink? OptOut,
    EmailLetterLink? FooterAction = null);

/// <param name="Lines">A paragraph's lines — a single `\n` inside a paragraph becomes a `&lt;br&gt;`.</param>
internal sealed record EmailLetterParagraph(IReadOnlyList<string> Lines);

/// <param name="Kind">How the value renders — see <see cref="EmailLetterFactKind"/>.</param>
internal sealed record EmailLetterFactRow(string Label, string Value, EmailLetterFactKind Kind);

/// <summary>
/// One notification inside a digest. It keeps its OWN mood — the eyebrow and its ink are the entry's, not
/// the container's — because the eyebrow is how a reader tells a settled thing from a deadline at a glance,
/// and a digest that flattened them all to РУХ would take that away exactly where there is most to sort.
/// </summary>
internal sealed record EmailLetterDigestEntry(
    EmailLetterMood Mood,
    string Eyebrow,
    string Subject,
    IReadOnlyList<EmailLetterParagraph> Prose);

internal sealed record EmailLetterLink(string Text, string Url);
