// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

/// <summary>
/// One version of a platform-owned legal instrument — the Privacy Policy or the Terms of Service —
/// that users are asked to consent to.
/// </summary>
/// <remarks>
/// <para><b>Scope: neither tenant nor actor.</b> This aggregate implements neither <c>ITenantOwned</c>
/// nor <c>IPlatformOwned</c>, and both omissions are deliberate. A <c>TenantId</c> would be an outright
/// defect — one document serves every tenant, and a tenant-scoped one would let a studio publish its
/// own privacy policy over the platform's. <c>IPlatformOwned</c> requires a <c>PlatformActorId</c>,
/// which is a PERSON (ADR-0016); there is no system actor in BuildingBlocks and inventing a sentinel
/// Guid would satisfy the platform-scope guard tests while lying about ownership. #3540 carried this as
/// a comment because naming a third scope is a shared-kernel decision; #3554 (DEC-075) took it, so the
/// scope now has a name — <see cref="IPlatformGlobal"/> — and a guard that fails if this aggregate ever
/// grows a TenantId or an ActorId.</para>
///
/// <para><b>Why not a <see cref="PlatformContentPage"/>.</b> That aggregate is identified by
/// (ActorId, Slug) and is freely editable while published. A legal document has no actor, is addressed
/// by its <see cref="LegalDocumentKind"/> at a stable top-level route, and — the load-bearing
/// difference — is IMMUTABLE once published, because editing text somebody already consented to
/// silently rewrites what they agreed to. That inverts the content page's central guard.</para>
///
/// <para><b>A new version is a new instance, never an edit.</b> The text a user accepted must stay
/// retrievable for as long as the consent record referencing it exists. Adding a TRANSLATION is not a
/// new version — the instrument has not changed, only the language it can be read in.</para>
/// </remarks>
public sealed class LegalDocument : IHasDomainEvents, IPlatformGlobal
{
    // DEC-304 item 4 (D34-K-L2b): a version is read in both languages of the product the day it takes effect, so it is not published with one.
    /// <summary>DEC-304 item 3 (D34-K-L2a): the date of effect of an announced version is at least this long after the publication.</summary>
    public static readonly TimeSpan MinimumAnnouncement = TimeSpan.FromDays(14);

    public static readonly IReadOnlyList<LocaleCode> RequiredLocales = [LocaleCode.Create("uk"), LocaleCode.Create("en")];

    private readonly List<object> _events = [];
    private readonly List<LegalDocumentTranslation> _translations = [];

    public LegalDocumentId Id { get; private set; }
    public LegalDocumentKind Kind { get; private set; }
    public DocumentVersion Version { get; private set; }
    public LegalDocumentStatus Status { get; private set; }

    /// <summary>The date the version takes legal effect. Null until published, never null after.</summary>
    public DateTimeOffset? EffectiveFrom { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<LegalDocumentTranslation> Translations => _translations.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private LegalDocument() { }

    private LegalDocument(LegalDocumentId id, LegalDocumentKind kind, DocumentVersion version, DateTimeOffset now)
    {
        Id = id;
        Kind = kind;
        Version = version;
        Status = LegalDocumentStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static LegalDocument Draft(LegalDocumentKind kind, DocumentVersion version, DateTimeOffset now)
    {
        var document = new LegalDocument(LegalDocumentId.New(), kind, version, now);
        document._events.Add(new LegalDocumentDrafted(document.Id, kind, version, now));
        return document;
    }

    /// <summary>Adds or replaces one locale's text. Only while the version is still a draft.</summary>
    public void SetTranslation(LocaleCode locale, string title, LegalBody body, DateTimeOffset now, string? changeSummary = null)
    {
        EnsureDraft();

        var existing = _translations.SingleOrDefault(t => t.Locale == locale);
        if (existing is null)
            _translations.Add(LegalDocumentTranslation.Create(locale, title, body, changeSummary));
        else
            existing.Replace(title, body, changeSummary);

        UpdatedAt = now;
    }

    /// <param name="previousVersionExists">
    /// True when an earlier version of this kind was ever published (current or superseded) — the aggregate cannot see its siblings, so the caller says.
    /// Then every translation must carry its «Що змінилося» (D32-K-L2): a reader of a new version is told what moved, in the language they read.
    /// It also decides whether a date of effect in the future is allowed: only a version that follows another can be announced, because the first version has nothing to wait behind.
    /// </param>
    /// <remarks>
    /// A date of effect up to <paramref name="now"/> publishes at once. A later one, at least <see cref="MinimumAnnouncement"/> ahead, announces the version
    /// (<see cref="LegalDocumentStatus.Announced"/>); <see cref="Activate"/> makes it the instrument in force at that date.
    /// </remarks>
    public void Publish(DateTimeOffset effectiveFrom, DateTimeOffset now, PlatformActorId? operatorId = null, string? reason = null, bool previousVersionExists = false)
    {
        if (Status != LegalDocumentStatus.Draft)
            throw new InvalidOperationException("legal.invalid_status_transition");

        if (_translations.Count == 0)
            throw new InvalidOperationException("legal.translation_required");

        if (MissingRequiredLocales().Count > 0)
            throw new InvalidOperationException("legal.locale_missing");

        if (previousVersionExists && _translations.Any(t => t.ChangeSummary is null))
            throw new InvalidOperationException("legal.change_summary_required");

        var announced = effectiveFrom > now;
        if (announced && !previousVersionExists)
            throw new InvalidOperationException("legal.effective_date_in_future");

        if (announced && effectiveFrom < now + MinimumAnnouncement)
            throw new InvalidOperationException("legal.effective_date_too_soon");

        Status = announced ? LegalDocumentStatus.Announced : LegalDocumentStatus.Published;
        EffectiveFrom = effectiveFrom;
        PublishedAt = now;
        UpdatedAt = now;
        _events.Add(new LegalDocumentPublished(Id, Kind, Version, effectiveFrom, now, operatorId, reason));
    }

    /// <summary>An announced version has reached its date: it becomes the instrument in force. The caller supersedes the version it replaces first.</summary>
    public void Activate(DateTimeOffset now)
    {
        if (Status != LegalDocumentStatus.Announced)
            throw new InvalidOperationException("legal.invalid_status_transition");

        if (EffectiveFrom is null || EffectiveFrom > now)
            throw new InvalidOperationException("legal.activation_not_due");

        Status = LegalDocumentStatus.Published;
        UpdatedAt = now;
        _events.Add(new LegalDocumentActivated(Id, Kind, Version, EffectiveFrom.Value, now));
    }

    /// <summary>
    /// Marks this version as replaced by a newer one. Still readable — a consent record taken against
    /// it must resolve to text forever — but no longer the current instrument.
    /// </summary>
    public void Supersede(DateTimeOffset now)
    {
        if (Status != LegalDocumentStatus.Published)
            throw new InvalidOperationException("legal.invalid_status_transition");

        Status = LegalDocumentStatus.Superseded;
        UpdatedAt = now;
        _events.Add(new LegalDocumentSuperseded(Id, Kind, Version, now));
    }

    /// <summary>The required locales that have no translation yet, in the order of <see cref="RequiredLocales"/>.</summary>
    public IReadOnlyList<LocaleCode> MissingRequiredLocales() =>
        [.. RequiredLocales.Where(locale => _translations.All(t => t.Locale != locale))];

    public LegalDocumentTranslation? FindTranslation(LocaleCode locale) =>
        _translations.SingleOrDefault(t => t.Locale == locale);

    private void EnsureDraft()
    {
        if (Status != LegalDocumentStatus.Draft)
            throw new InvalidOperationException("legal.document_is_published");
    }
}
