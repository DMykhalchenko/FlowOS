// SPDX-License-Identifier: Apache-2.0
using System.ComponentModel;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Caching.Hybrid;

namespace FlowOS.Web.SEO;

/// <summary>
/// When a teacher's page <c>/p/{slug}</c> or a space's pages <c>/s/{slug}</c> may be indexed (#10314): an empty profile is thin content, so it answers
/// for a person who follows a link but says <c>noindex, follow</c> and is advertised nowhere. One rule for the page head, the <c>X-Robots-Tag</c>, the
/// sitemap and IndexNow, so none of them can recommend a page another one hides.
/// </summary>
public static class PublicPageIndexing
{
    /// <summary>A bio shorter than this says nothing a search result could show.</summary>
    public const int MinBioLength = 100;

    /// <summary>A class in this many days either side of now keeps a page alive: one ahead to book, or one just held.</summary>
    public const int WindowDays = 30;

    public const string ThinDirective = "noindex, follow";

    /// <summary>The request item the existence middleware sets for a thin page, read by the document head.</summary>
    public const string ThinItemKey = "FlowOS.ThinPublicPage";

    public static bool IsPractitionerIndexable(string? bio, bool hasClass) =>
        hasClass && (bio?.Trim().Length ?? 0) >= MinBioLength;

    public static bool IsStudioIndexable(bool hasClass) => hasClass;
}

/// <summary>Who has a public class in the <see cref="PublicPageIndexing.WindowDays"/> window either side of now: the teachers (instructor or owner of the class) and the spaces that host one.</summary>
[ImmutableObject(true)]
public sealed record PublicClassActivity(
    IReadOnlySet<Guid> Actors,
    IReadOnlySet<Guid> Tenants,
    IReadOnlyDictionary<Guid, DateTimeOffset>? TenantLastOpened = null)
{
    /// <summary>When a space last opened a class for booking — a stored fact, so a schedule page's <c>lastmod</c> never says more than is known. Null when no class in the window carries the fact.</summary>
    public DateTimeOffset? LastOpened(Guid tenantId) => TenantLastOpened is not null && TenantLastOpened.TryGetValue(tenantId, out var at) ? at : null;

    public bool HasActor(Guid actorId) => Actors.Contains(actorId);

    public bool HasTenant(Guid tenantId) => Tenants.Contains(tenantId);
}

public interface IPublicClassActivity
{
    Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Reads the public schedule once for the whole platform and keeps it for a few minutes: every public page request asks, and the answer moves only
/// when a class is opened, cancelled or slides out of the window. A class stays <c>BookingOpen</c> after it is held, so the same read covers both halves.
/// One fresh scope per read (ADR-0014).
/// </summary>
internal sealed class PublicClassActivityReader(IServiceScopeFactory scopeFactory, TimeProvider clock, HybridCache cache) : IPublicClassActivity
{
    private const string CacheKey = "public-class-activity";
    private static readonly HybridCacheEntryOptions CacheFor = PublicReadCache.For(TimeSpan.FromMinutes(5));

    public async Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            CacheKey, this, static async (self, ct) => await self.ReadAsync(ct).ConfigureAwait(false),
            CacheFor, cancellationToken: cancellationToken).ConfigureAwait(false);

    private async Task<PublicClassActivity> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var now = clock.GetUtcNow();
        var slots = await scope.ServiceProvider.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(now.AddDays(-PublicPageIndexing.WindowDays), now.AddDays(PublicPageIndexing.WindowDays), HideLevel: HidingLevels.Everywhere), cancellationToken)
            .ConfigureAwait(false);

        return From(slots);
    }

    internal static PublicClassActivity From(IReadOnlyList<PublicSlotDto> slots)
    {
        var actors = new HashSet<Guid>();
        var tenants = new HashSet<Guid>();
        var lastOpened = new Dictionary<Guid, DateTimeOffset>();
        foreach (var slot in slots)
        {
            if (slot.InstructorActorId is { } instructor) actors.Add(instructor);
            if (slot.OwnerActorId is { } owner) actors.Add(owner);
            if (slot.TenantId is { } tenant)
            {
                tenants.Add(tenant);
                if (slot.BookingOpenedAtUtc is { } opened && (!lastOpened.TryGetValue(tenant, out var known) || opened > known))
                    lastOpened[tenant] = opened;
            }
        }

        return new PublicClassActivity(actors, tenants, lastOpened);
    }
}
