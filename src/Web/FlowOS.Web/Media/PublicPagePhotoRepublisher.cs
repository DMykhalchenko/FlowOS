// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Media;

/// <summary>
/// #13784 — product photos and photos of teachers without an account were uploaded under the space's PRIVATE key, while the pages that
/// show them are public, so a guest got 404. The store addresses a file by its full key, so changing the prefix in the row alone would lose
/// the file: the file is copied under the public key first, and only then the row is pointed at the copy.
/// Safe to repeat: the public key keeps the private one's random part, and the row moves only while it still names the photo that was read.
/// The private file stays where it is; nothing is deleted here.
/// </summary>
internal sealed class PublicPagePhotoRepublisher(
    ShopDbContext shop, SchedulingDbContext scheduling, IMediaStore store, ILogger<PublicPagePhotoRepublisher> logger)
{
    private const string MediaRoute = "/media/";
    private const string PrivateAvatarStart = MediaRoute + "t.";

    public async Task<PublicPagePhotoReport> RunAsync(CancellationToken cancellationToken)
    {
        var moved = 0;
        var missing = 0;

        var products = await shop.Products.AsNoTracking()
            .Where(p => p.Image != null)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.TenantId, p.Image })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var product in products)
        {
            if (PublicKeyOf(product.Image!.Value.Key, product.TenantId) is not { } target)
                continue;

            if (!await CopyAsync(product.Image.Value, target, cancellationToken).ConfigureAwait(false))
            {
                missing++;
                continue;
            }

            moved += await shop.Products
                .Where(p => p.Id == product.Id && p.TenantId == product.TenantId && p.Image == product.Image)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Image, (MediaRef?)target), cancellationToken).ConfigureAwait(false);
        }

        var instructors = await scheduling.StudioInstructors.AsNoTracking()
            .Where(i => i.AvatarUrl != null && i.AvatarUrl.StartsWith(PrivateAvatarStart))
            .OrderBy(i => i.Id)
            .Select(i => new { i.Id, i.TenantId, i.AvatarUrl })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var instructor in instructors)
        {
            var key = instructor.AvatarUrl![MediaRoute.Length..];
            if (PublicKeyOf(key, instructor.TenantId) is not { } target)
                continue;

            if (!await CopyAsync(MediaRef.From(key), target, cancellationToken).ConfigureAwait(false))
            {
                missing++;
                continue;
            }

            var url = MediaRoute + target.Key;
            moved += await scheduling.StudioInstructors
                .Where(i => i.Id == instructor.Id && i.TenantId == instructor.TenantId && i.AvatarUrl == instructor.AvatarUrl)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.AvatarUrl, url), cancellationToken).ConfigureAwait(false);
        }

        if (moved > 0 || missing > 0)
            logger.LogInformation("Public page photos: {Moved} moved to a public key, {Missing} left because the file is not in the store or could not be copied.", moved, missing);

        return new PublicPagePhotoReport(moved, missing);
    }

    // Only the row's OWN space may publish the file: a key of another space in the row is not this space's to make public.
    private static MediaRef? PublicKeyOf(string key, TenantId owner)
    {
        if (!MediaScope.TryFromKey(key, out var scope) || scope.Kind != MediaOwnerKind.Tenant || scope.AsTenantId() != owner)
            return null;

        return MediaRef.From(MediaScope.ForPublicTenant(owner).ToKey(Guid.ParseExact(key[(key.LastIndexOf('.') + 1)..], "N")));
    }

    // A file the store cannot read or write now keeps its row and is tried again on the next pass: one bad file must not hold back the rest.
    private async Task<bool> CopyAsync(MediaRef source, MediaRef target, CancellationToken cancellationToken)
    {
        var copied = false;
        try
        {
            foreach (var variant in Enum.GetValues<MediaVariant>())
            {
                if (await store.GetAsync(source, variant, cancellationToken).ConfigureAwait(false) is not { } content)
                    continue;

                await store.PutAsync(target, variant, content, cancellationToken).ConfigureAwait(false);
                copied = true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Public page photos: {Key} was not copied; its row keeps the old photo.", source.Key);
            return false;
        }

        return copied;
    }
}

internal sealed record PublicPagePhotoReport(int Moved, int Missing);
