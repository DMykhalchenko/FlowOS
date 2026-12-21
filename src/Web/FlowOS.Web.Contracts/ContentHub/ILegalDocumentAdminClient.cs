// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.ContentHub;

public interface ILegalDocumentAdminClient
{
    Task<IReadOnlyList<LegalDocumentVersionDto>> GetVersionsAsync(LegalDocumentKind kind, CancellationToken ct);
    Task<LegalDocumentVersionDto?> GetVersionAsync(Guid id, CancellationToken ct);
    Task<LegalDocumentVersionDto> DraftAsync(LegalDocumentKind kind, CancellationToken ct);
    Task<LegalDocumentVersionDto> SetTranslationAsync(Guid id, string locale, string title, string bodyMarkdown, string? changeSummary, CancellationToken ct);
    // `effectiveFrom` null publishes at once; a date at least 14 days ahead announces the version (DEC-304 item 3, #7558).
    Task<LegalDocumentVersionDto> PublishAsync(Guid id, OperatorContext @operator, string reason, DateTimeOffset? effectiveFrom, CancellationToken ct);
}
