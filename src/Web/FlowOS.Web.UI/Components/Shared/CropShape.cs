// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// #2933 — the shape of FlowUpload's crop selection. A surface states the shape it needs; the control
/// never infers it from the image or from which page it happens to be on.
public enum CropShape
{
    /// Unconstrained selection — the gallery, where a photo is whatever the practitioner framed.
    Free,

    /// 1:1 with a round mask — the avatar. Round is a MASK, not a crop: the bytes stay square, so the
    /// same image still renders correctly anywhere it is shown unmasked.
    Square,

    /// 16:9 — the class cover and the hall photo, both of which render into wide frames.
    Wide,

    /// 3:4, the portrait frame of the profile hero — the cover of the gallery (DEC-177, boards GalleryEditCrop, DeskGalleryEditCrop). A fixed frame with a
    /// thirds grid; the photo moves behind it, as for the other fixed shapes.
    Portrait,

    /// 9:16, the frame of a story (#14115, board EventStoryPhoto), with the same thirds grid.
    Story
}

/// The result of a crop: bytes that never existed as a file on disk.
///
/// This is deliberately NOT an `InputFileChangeEventArgs`. After a crop there is no picked file any
/// more — fabricating one would let a caller believe it holds what the person chose from their device,
/// when it holds a canvas re-encode of part of it.
public sealed record CroppedImage(byte[] Bytes, string ContentType, string FileName, double? FocusX = null, double? FocusY = null);
