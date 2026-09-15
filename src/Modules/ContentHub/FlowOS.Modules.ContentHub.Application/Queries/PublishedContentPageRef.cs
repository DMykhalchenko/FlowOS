// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>
/// A published tenant content page, reduced to the two values a public URL needs (#3726).
/// Deliberately not the <see cref="Domain.Aggregates.ContentPage"/> aggregate: the sitemap enumerates
/// every published page on the platform, and loading whole aggregates (with their blocks) to read two
/// strings would make the cost of the read grow with the size of the content rather than its count.
/// </summary>
public sealed record PublishedContentPageRef(TenantId TenantId, string Slug, DateTimeOffset UpdatedAt);
