// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Conversion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

/// <summary>
/// The operator's end of the conversion lead queue (#4076).
/// </summary>
public interface IConversionLeadAdminClient
{
    Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatusAsync(
        ConversionLeadStatus status, CancellationToken cancellationToken);

    Task<ConversionLeadResult> ResolveAsync(
        Guid leadId, bool answered, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    // #7588 — the board's chips are sets of statuses («У роботі» is Answered and BookingShown).
    Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatesAsync(
        IReadOnlyCollection<ConversionLeadStatus> statuses, CancellationToken cancellationToken);

    Task<ConversionLeadResult> AdvanceAsync(
        Guid leadId, ConversionLeadStep step, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    // The key «Показати контакт»: audited, and refused for a closed lead (DEC-323).
    Task<ConversionLeadRevealResult> RevealContactAsync(
        Guid leadId, OperatorContext @operator, string reason, CancellationToken cancellationToken);

    Task<IReadOnlyList<ConversionLeadCityCount>> GetCitiesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="ConversionLeadQueueItem"/> with <see cref="ResolvedByActorId"/> resolved to something an
/// operator can read (#6022: the application DTO carries only the raw actor id — a display name is a
/// Web-layer decoration, same split as <c>AuditEntryView</c>/<c>OperatorAuditAdminClient</c>).
/// </summary>
public sealed record ConversionLeadQueueRow(
    Guid Id,
    string Name,
    string Email,
    string City,
    string? Discipline,
    DateTimeOffset SubmittedAtUtc,
    string? ResolvedByDisplay,
    DateTimeOffset? ResolvedAtUtc,
    ConversionLeadRole? Role = null,
    ConversionLeadStatus Status = ConversionLeadStatus.Unanswered,
    string? MaskedContact = null,
    DateTimeOffset? ScheduleMovedAtUtc = null);

/// <summary>The contact the key «Показати контакт» returns — the full value, shown once, with its kind.</summary>
public sealed record ConversionLeadRevealResult(bool Success, string? ErrorCode, LeadContactKind? Kind, string? Value)
{
    public static ConversionLeadRevealResult Ok(LeadContactKind kind, string value) => new(true, null, kind, value);
    public static ConversionLeadRevealResult Fail(string errorCode) => new(false, errorCode, null, null);
}

public sealed record ConversionLeadResult(bool Success, string? ErrorCode)
{
    public static ConversionLeadResult Ok() => new(true, null);
    public static ConversionLeadResult Fail(string errorCode) => new(false, errorCode);
}
