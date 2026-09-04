// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Сторінки» wearing the TEACHER facet (#5013) — the actor-scoped twin of ContentPagesFeedSource.
//
// The Practitioner Content Hub (`/practitioner/content`) had no entry point at all: the gear item the
// canon named was removed by the ratified #2132 settings-ring redesign and nothing replaced it, so a
// practitioner could hold a populated, publicly-live page at `/p/{slug}/pages/{page-slug}` and have no
// in-product way to open it. page-canon §5a forbids putting it back in settings — it is a content
// destination, not a setting — so the entry point is the cell that already exists.
//
// WHY THE FACET DECIDES THE SUBJECT, and why that orphans nobody: `Host` is granted in exactly one
// place, immediately after a tenant is provisioned (AccountEndpoints, #2777 — "provisioning a studio is
// choosing to be its host… both doors into the Host facet come through here"). So Host implies a
// tenant. An independent practitioner never holds Host, has no tenant, and therefore has no tenant
// pages this rule could hide; someone holding both facets reaches either set by switching the one they
// wear. That was measured before the rule was written, because the mirror-image bug — hiding a host's
// tenant pages — is the same defect this fixes.
//
// Same non-time contract as the tenant twin: a page is a document, so the window arguments are accepted
// and IGNORED (page-canon §6), and the actor's own page set is what bounds the read.
internal sealed class PlatformContentPagesFeedSource
{
    // The whole actor page set in one read, newest-updated first — the same shape and the same reasoning
    // as ContentAdminClient's unpaged read for the tenant cell: the set is small by nature, and a page
    // hidden for being on page 2 is the bug this cell exists to end.
    private const int AllPages = 200;

    private readonly IPlatformContentAdminClient _content;
    private readonly IPractitionerClient _practitioners;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public PlatformContentPagesFeedSource(
        IPlatformContentAdminClient content,
        IPractitionerClient practitioners,
        IStringLocalizer<PublicResource> localizer)
    {
        _content = content;
        _practitioners = practitioners;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // status: null — every state, exactly like the tenant cell. A draft is the row the practitioner
        // most needs to reach; filtering to Published would hide it and leave the hub unreachable for
        // the one case that matters most.
        var pages = await _content
            .GetPagesAsync(actorId, status: null, page: 1, pageSize: AllPages, cancellationToken)
            .ConfigureAwait(false);
        if (pages.Items.Count == 0) return [];

        // One profile read for the whole cell — every row's public URL shares the actor's slug.
        var profile = await _practitioners.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);

        return [.. pages.Items.Select(p =>
            (IEventFeedItem)new ContentPageFeedItem(p, LocalizeStatus(p.Status), PublicUrl(profile?.Slug, p.Slug)))];
    }

    // ContentPageListItemDto.Status is the raw enum name and must not reach the UI unlocalized (#2440's
    // leak). An unmapped status falls back to its own name rather than to an empty row: a new status
    // shipping before its resource string should look untranslated, not invisible.
    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"ContentPage.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }

    // The public address the page answers on. Without a resolvable actor slug there is no public URL to
    // show — render the page's own slug rather than a broken link shaped like a real one, the same
    // refusal the tenant twin makes for a studio with no slug.
    private static string PublicUrl(string? actorSlug, string pageSlug) =>
        string.IsNullOrWhiteSpace(actorSlug) ? $"/{pageSlug}" : $"/p/{actorSlug}/pages/{pageSlug}";
}
