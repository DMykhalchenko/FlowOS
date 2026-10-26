using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeConversionLeadRepository : IConversionLeadRepository
{
    private readonly List<ConversionLead> _stored = [];

    public IReadOnlyList<ConversionLead> Stored => _stored;
    public int SaveCount { get; private set; }

    // Mirrors ConversionLeadRepository: email is already normalized by the VO, city compared case-insensitively.
    public Task<ConversionLead?> FindByEmailAndCityAsync(Email email, string city, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(
            l => l.Email == email && string.Equals(l.City, city, StringComparison.OrdinalIgnoreCase)));

    // Mirrors ConversionLeadRepository: the contact is normalised by LeadContact, city compared case-insensitively.
    public Task<ConversionLead?> FindByContactAndCityAsync(LeadContact contact, string city, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(
            l => l.Contact == contact && string.Equals(l.City, city, StringComparison.OrdinalIgnoreCase)));

    public Task<ConversionLead?> FindByIdAsync(ConversionLeadId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(l => l.Id == id));

    // Mirrors ConversionLeadRepository: unanswered oldest-first, resolved statuses newest-resolved-first.
    public Task<IReadOnlyList<ConversionLead>> GetByStatusAsync(
        ConversionLeadStatus status, int limit, CancellationToken cancellationToken)
    {
        var matching = _stored.Where(l => l.Status == status);
        var ordered = status == ConversionLeadStatus.Unanswered
            ? matching.OrderBy(l => l.SubmittedAtUtc)
            : matching.OrderByDescending(l => l.ResolvedAtUtc);

        return Task.FromResult<IReadOnlyList<ConversionLead>>([.. ordered.Take(limit)]);
    }

    public Task<IReadOnlyList<ConversionLead>> GetByStatusesAsync(
        IReadOnlyCollection<ConversionLeadStatus> statuses, int limit, CancellationToken cancellationToken)
    {
        var matching = _stored.Where(l => statuses.Contains(l.Status));
        var ordered = statuses.All(s => s is ConversionLeadStatus.Unanswered or ConversionLeadStatus.Answered or ConversionLeadStatus.BookingShown)
            ? matching.OrderBy(l => l.SubmittedAtUtc)
            : matching.OrderByDescending(l => l.ResolvedAtUtc);

        return Task.FromResult<IReadOnlyList<ConversionLead>>([.. ordered.Take(limit)]);
    }

    public Task<IReadOnlyList<ConversionLeadCityCount>> CountByCitySinceAsync(
        DateTimeOffset sinceUtc, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ConversionLeadCityCount>>([.. _stored
            .Where(l => l.SubmittedAtUtc >= sinceUtc)
            .GroupBy(l => l.City, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ConversionLeadCityCount(g.Max(l => l.City)!, g.Count()))
            .OrderByDescending(c => c.Applications).ThenBy(c => c.City, StringComparer.Ordinal)
            .Take(limit)]);

    public Task AddAsync(ConversionLead lead, CancellationToken cancellationToken)
    {
        _stored.Add(lead);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
