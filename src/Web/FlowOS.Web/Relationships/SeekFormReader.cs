// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

// The form of a link as the app asks for it (#14038), over the client of the site's page: whose link it is comes as a slug, and the ids it stands for do not leave.
internal sealed class SeekFormReader(ISeekFormClient seek) : ISeekFormReader
{
    public async Task<SeekFormView?> FindAsync(SeekTargetKind kind, string slug, CancellationToken cancellationToken) =>
        (await TargetAsync(kind, slug, cancellationToken).ConfigureAwait(false))?.View;

    public async Task<Guid?> SendAsync(PlatformActorId student, SeekTargetKind kind, string slug, SeekRequestDraft draft, CancellationToken cancellationToken) =>
        await TargetAsync(kind, slug, cancellationToken).ConfigureAwait(false) is { } target
            ? await seek.SendAsync(student, target, SeekFormState.Of(draft), cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, SeekTargetKind kind, string slug, Guid requestId, CancellationToken cancellationToken) =>
        await TargetAsync(kind, slug, cancellationToken).ConfigureAwait(false) is { } target
            ? await seek.GetSentAsync(student, requestId, target, cancellationToken).ConfigureAwait(false)
            : null;

    private Task<SeekFormTarget?> TargetAsync(SeekTargetKind kind, string slug, CancellationToken cancellationToken) => kind switch
    {
        SeekTargetKind.Space => seek.FindSpaceAsync(slug, cancellationToken),
        SeekTargetKind.Teacher => seek.FindTeacherAsync(slug, cancellationToken),
        _ => Task.FromResult<SeekFormTarget?>(seek.General()),
    };
}
