// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Web.ContentHub;

public interface IPublicLegalDocumentClient
{
    // `version` opens the announced version by its number before its date (#7558); null, or any other number, serves the version in force.
    Task<PublicLegalDocumentDto?> GetPublishedAsync(LegalDocumentKind kind, string locale, CancellationToken ct, int? version = null);
}
