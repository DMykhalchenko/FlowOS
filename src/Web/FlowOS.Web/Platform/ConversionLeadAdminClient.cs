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

// Each operation resolves its handler from a fresh DI child scope rather than constructor-injecting it,
// so an overlapping read never shares (and races on) the one circuit-scoped DbContext (#2453, ADR-0014).
public sealed class ConversionLeadAdminClient : IConversionLeadAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ConversionLeadAdminClient> _logger;
    private readonly TimeProvider _clock;

    public ConversionLeadAdminClient(IServiceScopeFactory scopeFactory, ILogger<ConversionLeadAdminClient> logger, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _clock = clock;
    }

    public async Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatusAsync(
        ConversionLeadStatus status, CancellationToken cancellationToken)
    {
        IReadOnlyList<ConversionLeadQueueItem> items;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<GetConversionLeadsByStatusQueryHandler>();
            items = await handler
                .HandleAsync(new GetConversionLeadsByStatusQuery(status), cancellationToken)
                .ConfigureAwait(false);
        }

        return await ToRowsAsync(items, cancellationToken);
    }

    public async Task<IReadOnlyList<ConversionLeadQueueRow>> GetByStatesAsync(
        IReadOnlyCollection<ConversionLeadStatus> statuses, CancellationToken cancellationToken)
    {
        IReadOnlyList<ConversionLeadQueueItem> items;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<GetConversionLeadsInStatesQueryHandler>();
            items = await handler
                .HandleAsync(new GetConversionLeadsInStatesQuery(statuses), cancellationToken)
                .ConfigureAwait(false);
        }

        return await ToRowsAsync(items, cancellationToken);
    }

    public async Task<ConversionLeadResult> AdvanceAsync(
        Guid leadId, ConversionLeadStep step, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AdvanceConversionLeadHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new AdvanceConversionLeadCommand(new ConversionLeadId(leadId), step, @operator, reason),
                    _clock.GetUtcNow(),
                    cancellationToken)
                .ConfigureAwait(false);
            return ConversionLeadResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return ConversionLeadResult.Fail(ex.Message);
        }
    }

    public async Task<ConversionLeadRevealResult> RevealContactAsync(
        Guid leadId, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RevealConversionLeadContactHandler>();
        try
        {
            var revealed = await handler
                .HandleAsync(new RevealConversionLeadContactCommand(new ConversionLeadId(leadId), @operator, reason), cancellationToken)
                .ConfigureAwait(false);
            return ConversionLeadRevealResult.Ok(revealed.Kind, revealed.Value);
        }
        catch (InvalidOperationException ex)
        {
            return ConversionLeadRevealResult.Fail(ex.Message);
        }
    }

    public async Task<IReadOnlyList<ConversionLeadCityCount>> GetCitiesAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetConversionLeadCitiesQueryHandler>();
        return await handler
            .HandleAsync(new GetConversionLeadCitiesQuery(_clock.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<ConversionLeadQueueRow>> ToRowsAsync(
        IReadOnlyList<ConversionLeadQueueItem> items, CancellationToken cancellationToken)
    {
        // Names are a decoration, never a dependency: the rows above are the evidence (same rule as
        // OperatorAuditAdminClient), so a failed look-up degrades to the id rather than failing the page.
        var operators = await TryResolveOperatorsAsync(items, cancellationToken);
        return [.. items.Select(i => new ConversionLeadQueueRow(
            i.Id, i.Name, i.Email ?? string.Empty, i.City, i.Discipline, i.SubmittedAtUtc,
            i.ResolvedByActorId is { } actor
                ? operators.TryGetValue(actor, out var display) ? display : Short(actor)
                : null,
            i.ResolvedAtUtc, i.Role, i.Status, i.MaskedContact, i.ScheduleMovedAtUtc))];
    }

    public async Task<ConversionLeadResult> ResolveAsync(
        Guid leadId, bool answered, OperatorContext @operator, string reason, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolveConversionLeadHandler>();
        try
        {
            await handler
                .HandleAsync(
                    new ResolveConversionLeadCommand(new ConversionLeadId(leadId), answered, @operator, reason),
                    cancellationToken)
                .ConfigureAwait(false);
            return ConversionLeadResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate's dot-namespaced keys (conversion.lead_already_resolved,
            // conversion.lead_not_found) reach the page as codes it localizes — never as a raw exception
            // message.
            return ConversionLeadResult.Fail(ex.Message);
        }
    }

    private async Task<IReadOnlyDictionary<Guid, string>> TryResolveOperatorsAsync(
        IReadOnlyList<ConversionLeadQueueItem> items, CancellationToken cancellationToken)
    {
        var ids = items.Select(i => i.ResolvedByActorId).OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var accounts = await scope.ServiceProvider.GetRequiredService<IPersonAccountReader>()
                .FindByIdsAsync(ids, cancellationToken).ConfigureAwait(false);
            return accounts
                .Select(a => (a.AccountId, Display: a.Email ?? a.PhoneMasked))
                .Where(a => a.Display is not null)
                .ToDictionary(a => a.AccountId, a => a.Display!);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Operator names could not be resolved for the conversion lead queue; rows fall back to ids");
            return new Dictionary<Guid, string>();
        }
    }

    private static string Short(Guid id) => id.ToString("N")[..8];
}
