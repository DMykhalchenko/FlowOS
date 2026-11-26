// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Conversion;

public sealed class ConversionLeadRepository : IConversionLeadRepository
{
    private readonly PlatformDbContext _db;
    public ConversionLeadRepository(PlatformDbContext db) => _db = db;

    public Task<ConversionLead?> FindByEmailAndCityAsync(Email email, string city, CancellationToken cancellationToken)
    {
        // Email is already normalized (the VO lower-cases it); city is compared case-insensitively so
        // "Kyiv" and "kyiv" dedupe to one lead. Translates to `lower(city) = @cityLower`, backed by the
        // functional unique index uq_conversion_leads_email_city on (email, lower(city)).
        var cityLower = city.ToLowerInvariant();
        return _db.ConversionLeads.FirstOrDefaultAsync(
            l => l.Email == email && l.City.ToLower() == cityLower, cancellationToken);
    }

    public Task<ConversionLead?> FindByContactAndCityAsync(LeadContact contact, string city, CancellationToken cancellationToken)
    {
        // The contact is normalised by LeadContact.TryParse (a phone in one form, a handle lower-cased with its @),
        // so the comparison is plain; the city is compared case-insensitively like the e-mail rule above, backed by
        // the functional unique index uq_conversion_leads_contact_city on (contact, lower(city)).
        var cityLower = city.ToLowerInvariant();
        return _db.ConversionLeads.FirstOrDefaultAsync(
            l => l.Contact == contact && l.City.ToLower() == cityLower, cancellationToken);
    }

    public Task<ConversionLead?> FindByIdAsync(ConversionLeadId id, CancellationToken cancellationToken)
        => _db.ConversionLeads.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    // Unanswered: oldest first — a public visitor waiting for a reply is who this queue is worked for.
    // Answered/Dismissed (#5982): newest-resolved-first — history, read backwards from what just
    // happened rather than forward from what has waited longest.
    public async Task<IReadOnlyList<ConversionLead>> GetByStatusAsync(
        ConversionLeadStatus status, int limit, CancellationToken cancellationToken)
    {
        var query = _db.ConversionLeads.Where(l => l.Status == status);
        query = status == ConversionLeadStatus.Unanswered
            ? query.OrderBy(l => l.SubmittedAtUtc).ThenBy(l => l.Id)
            : query.OrderByDescending(l => l.ResolvedAtUtc).ThenByDescending(l => l.Id); // #11449 — the cut at `limit` keeps one set

        return await query.Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // #7588 — a chip is a set of statuses. All open → oldest-submitted first; anything closed → newest-resolved first.
    public async Task<IReadOnlyList<ConversionLead>> GetByStatusesAsync(
        IReadOnlyCollection<ConversionLeadStatus> statuses, int limit, CancellationToken cancellationToken)
    {
        var query = _db.ConversionLeads.Where(l => statuses.Contains(l.Status));
        var allOpen = statuses.All(s => s is ConversionLeadStatus.Unanswered or ConversionLeadStatus.Answered or ConversionLeadStatus.BookingShown);
        query = allOpen
            ? query.OrderBy(l => l.SubmittedAtUtc).ThenBy(l => l.Id)
            : query.OrderByDescending(l => l.ResolvedAtUtc).ThenByDescending(l => l.Id); // #11449 — the cut at `limit` keeps one set

        return await query.Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // Grouped on lower(city) like the dedupe rule, so «Kyiv» and «kyiv» are one city; the spelling shown is the lexically
    // greatest one, which is stable between calls.
    public async Task<IReadOnlyList<ConversionLeadCityCount>> CountByCitySinceAsync(
        DateTimeOffset sinceUtc, int limit, CancellationToken cancellationToken)
    {
        var rows = await _db.ConversionLeads
            .Where(l => l.SubmittedAtUtc >= sinceUtc)
            .GroupBy(l => l.City.ToLower())
            .Select(g => new { City = g.Max(l => l.City), Applications = g.Count() })
            .OrderByDescending(r => r.Applications).ThenBy(r => r.City)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(r => new ConversionLeadCityCount(r.City!, r.Applications))];
    }

    public Task AddAsync(ConversionLead lead, CancellationToken cancellationToken)
    {
        _db.ConversionLeads.Add(lead);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
