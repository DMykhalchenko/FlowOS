// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Attribution;

/// <summary>
/// Where a booking's first touch came from, as one of a few channels (#9981). Computed on read from the
/// stored <see cref="AttributionInfo"/>, never persisted, so the numbers are explicit only to be readable.
/// </summary>
public enum AttributionChannel
{
    /// <summary>No attribution at all: a typed address, a bookmark, an app, or a referrer that was stripped.</summary>
    Direct = 0,

    /// <summary>A search engine sent the visitor and the link carried no campaign of its own.</summary>
    Organic = 1,

    Maps = 2,

    Social = 3,

    /// <summary>The embeddable booking widget on a studio's own site.</summary>
    Widget = 4,

    /// <summary>A printed or displayed QR code.</summary>
    Qr = 5,

    /// <summary>A campaign the owner tagged (utm_*) that is none of the above — e-mail, a newsletter, an ad.</summary>
    Campaign = 6,

    /// <summary>A site that is none of the above linked here, with no campaign tag.</summary>
    Referral = 7,
}
