// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Media;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Profile;

// #2666 — THE PERSON'S FACE, WHICH THE PRODUCT HAD NOWHERE TO PUT.
//
// The avatar hung off `PractitionerProfile`, and a student has no practitioner profile — so a student could
// not have an avatar at all. Not a failing upload: there was no control to press, no column to write, and
// the student hero returned `AvatarRef: null` as a literal. The page looked finished.
//
// The IMAGE was always the person's — the practitioner path uploads it under `MediaScope.ForPlatform(actorId)`,
// keyed to the human, not to a studio or a role. Only the POINTER was filed under a role. This client writes
// the pointer where the image already lived.
public interface IPersonAvatarClient
{
    Task<string?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// Faces for many people at once. The feeds render a row per teacher and a row per new student —
    /// resolving each face with its own round-trip would be one query per row (#2681).
    Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
        IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken cancellationToken);

    /// Uploads the image and points the person at it. Returns the ref the person now has: the new one, or the stored one when a concurrent
    /// change of the account kept the pointer from moving.
    Task<string?> SetAsync(
        PlatformActorId actorId, string contentType, Stream stream, CancellationToken cancellationToken);

    Task ClearAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

// Resolved per operation from a fresh scope (ADR-0014). The profile page and the shell around it share one
// circuit, so they share one DbContext — and `UserManager` holds one. Constructor-injecting it would put this
// client in the same overlapping-read race that crashed /me/settings (#2453).
public sealed class PersonAvatarClient : IPersonAvatarClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PersonAvatarClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<string?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var user = await FindAsync(scope.ServiceProvider, actorId).ConfigureAwait(false);
        return user?.AvatarRef;
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
        IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0)
            return new Dictionary<Guid, string>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var ids = actorIds.Select(a => a.Value).Distinct().ToArray();

        // Only the people who HAVE a face come back. A missing key means «no photo», which every caller
        // already renders as the initial-letter fallback — an absent row is not an error to invent one for.
        return await users.Users
            .Where(u => ids.Contains(u.Id) && u.AvatarRef != null)
            .Select(u => new { u.Id, u.AvatarRef })
            .ToDictionaryAsync(u => u.Id, u => u.AvatarRef!, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string?> SetAsync(
        PlatformActorId actorId, string contentType, Stream stream, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        // #12132 — a tombstoned account takes no new face: the erasure skips a deleted account, so a file attached here would never leave storage.
        var user = await users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false) is { IsDeleted: false } found
            ? found
            : throw new InvalidOperationException("user.not_found");

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        // Upload FIRST, point second. The other order can leave the person pointing at an image that was
        // never stored — a broken face is worse than the old one.
        var mediaRef = await sp.GetRequiredService<MediaUploadService>()
            .UploadAsync(
                new MediaContent(buffer.ToArray(), contentType),
                MediaScope.ForPlatform(actorId),
                cancellationToken)
            .ConfigureAwait(false);

        var previous = user.AvatarRef;
        user.SetAvatar(mediaRef.Key);
        if (!(await users.UpdateAsync(user).ConfigureAwait(false)).Succeeded)
        {
            // #12132 — the pointer did not move (a concurrent change of the same account): the new file is nobody's, and the face that stays is the
            // stored one, so that is what the caller shows.
            await DeleteReplacedAsync(sp, mediaRef.Key, cancellationToken).ConfigureAwait(false);
            return previous;
        }

        await DeleteReplacedAsync(sp, previous, cancellationToken).ConfigureAwait(false);
        return mediaRef.Key;
    }

    public async Task ClearAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is null) return;

        var previous = user.AvatarRef;
        user.ClearAvatar();
        if ((await users.UpdateAsync(user).ConfigureAwait(false)).Succeeded)
            await DeleteReplacedAsync(sp, previous, cancellationToken).ConfigureAwait(false);
    }

    // #12132 — a replaced or cleared face is deleted from storage once nothing points at it any more. Before this every earlier avatar stayed
    // in the store unreferenced, and the account deletion (PlatformAccountErasureHandler) could not reach a file no record names. Deleted after
    // the pointer moved, and only when the update succeeded. Best-effort: the change is already saved, so a storage failure is logged and
    // leaves an orphan rather than failing a change the person can see took effect.
    private static async Task DeleteReplacedAsync(IServiceProvider sp, string? previous, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(previous))
            return;

        try
        {
            await sp.GetRequiredService<IMediaStore>().DeleteAsync(MediaRef.From(previous), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sp.GetRequiredService<ILogger<PersonAvatarClient>>().LogWarning(ex, "Replaced avatar file {MediaRef} was not deleted", previous);
        }
    }

    private static async Task<FlowOSUser?> FindAsync(IServiceProvider sp, PlatformActorId actorId)
        => await sp.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(actorId.Value.ToString())
            .ConfigureAwait(false);
}
