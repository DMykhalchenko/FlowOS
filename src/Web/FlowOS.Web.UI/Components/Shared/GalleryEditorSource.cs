// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// What <see cref="GalleryEditor"/> asks of the gallery it edits — the same four things for a practitioner's and a space's, each answering with the photos the server
/// holds afterwards, in order. The host builds it once it knows whose gallery it is; the editor never learns whether that is a person or a studio.
/// </summary>
public sealed record GalleryEditorSource(
    Func<string, Stream, long, CancellationToken, Task<IReadOnlyList<string>>> AddAsync,
    Func<string, CancellationToken, Task<IReadOnlyList<string>>> RemoveAsync,
    Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<string>>> ReorderAsync,
    Func<double, double, CancellationToken, Task> SetCoverFocusAsync);
