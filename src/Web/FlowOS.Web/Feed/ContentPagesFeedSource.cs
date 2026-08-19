// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Сторінки» (#2510, epic #2473) — the studio's Content-Hub pages, replacing the retired /admin/content
// index. The first folded cell whose items are NOT events: a page is a document, so there is no date
// window (one would hide the studio's About page for being old). What bounds the read is the tenant's
// page set itself, which is small by nature — page-canon §6 requires a non-time-shaped cell to say so.
//
// The window arguments are therefore accepted and IGNORED, exactly as NewStudentsFeedSource does for its
// relationship feed. That is a deliberate contract, not an oversight.
internal sealed class ContentPagesFeedSource
{
    private readonly IContentAdminClient _content;
    private readonly IStudioSettingsClient _studio;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public ContentPagesFeedSource(
        IContentAdminClient content, IStudioSettingsClient studio, IStringLocalizer<PublicResource> localizer)
    {
        _content = content;
        _studio = studio;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var pages = await _content.GetAllPagesAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (pages.Count == 0) return [];

        // One slug read for the whole cell — the public URL of every row shares it.
        var slug = await _studio.GetSlugAsync(tenantId, cancellationToken).ConfigureAwait(false);

        return pages
            .Select(p => (IEventFeedItem)new ContentPageFeedItem(p, LocalizeStatus(p.Status), PublicUrl(slug, p.Slug)))
            .ToList();
    }

    // ContentPageListItemDto.Status is ContentPageStatus.ToString() — a raw enum name that must not reach
    // the UI unlocalized. An unmapped status falls back to its own name rather than to an empty row: a new
    // status shipping before its resource string should look untranslated, not invisible.
    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"ContentPage.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }

    // The public address the page answers on. Without a resolvable studio slug there is no public URL to
    // show — render the page's own slug rather than a broken link shaped like a real one.
    private static string PublicUrl(string? studioSlug, string pageSlug) =>
        string.IsNullOrWhiteSpace(studioSlug) ? $"/{pageSlug}" : $"/pages/{studioSlug}/{pageSlug}";
}
