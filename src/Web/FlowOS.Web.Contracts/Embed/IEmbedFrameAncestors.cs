// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.Caching.Memory;
using System.Text.RegularExpressions;

namespace FlowOS.Web.Embed;

// ADR-0024 §3 — which origins may frame a studio's booking widget. An EMPTY answer means "nobody":
// the caller then sends the app-wide `frame-ancestors 'none'`, so every way this can fail to produce a
// list — the feature dark, an unknown slug, a studio off the Pro plan, no site declared, or the read
// itself throwing — fails CLOSED.
public interface IEmbedFrameAncestors
{
    Task<IReadOnlyList<string>> ForStudioAsync(string slug, CancellationToken cancellationToken);

    // The same decision with the studio's colour beside it — what the loader needs to draw the trigger.
    // Null exactly when ForStudioAsync is empty: a studio whose widget may be framed by nobody has no door.
    Task<EmbedStudio?> DescribeAsync(string slug, CancellationToken cancellationToken);
}

public sealed record EmbedStudio(IReadOnlyList<string> Origins, string ColourHex, string InkHex);
