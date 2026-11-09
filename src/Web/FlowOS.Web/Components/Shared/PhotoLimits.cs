// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// D52-P7 (#9865): ONE limit for every photo control — the avatar, the logo, the gallery and the covers: 10 MB a file, up to 12 photos in a gallery. The hint says it BEFORE a file is chosen
// («JPEG, PNG, WebP · до 10 МБ · до 12 фото»), so a person never learns the limit from a refusal. The hub's receive size and MediaUploadPolicy are sized to it (CropInteropMessageSizeTests).
public static class PhotoLimits
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public const int MaxGalleryPhotos = 12;
}
