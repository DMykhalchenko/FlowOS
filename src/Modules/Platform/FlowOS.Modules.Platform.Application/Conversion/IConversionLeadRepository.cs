// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

public sealed record ConversionLeadCityCount(string City, int Applications);

public interface IConversionLeadRepository
{
    // Dedupe lookup for the (Email, City) idempotency rule — a double-submit must not create a duplicate lead.
    Task<ConversionLead?> FindByEmailAndCityAsync(Email email, string city, CancellationToken cancellationToken);

    // #7575 — the same idempotency rule for an application from the board's form, keyed on its contact.
    Task<ConversionLead?> FindByContactAndCityAsync(LeadContact contact, string city, CancellationToken cancellationToken);

    // #4076 — the operator queue lookup, by primary key.
    Task<ConversionLead?> FindByIdAsync(ConversionLeadId id, CancellationToken cancellationToken);

    // #4076/#5982 — leads in one status. Unanswered sorts oldest-first (the queue an operator works
    // down); Answered/Dismissed sort newest-resolved-first (history read backwards from "what did we
    // just do" — spec → Behaviour).
    Task<IReadOnlyList<ConversionLead>> GetByStatusAsync(
        ConversionLeadStatus status, int limit, CancellationToken cancellationToken);

    // #7588 — the leads in any of several statuses: the board's «У роботі» chip is Answered and BookingShown together.
    // Open statuses sort oldest-first (work down from who has waited longest), closed ones newest-resolved-first.
    Task<IReadOnlyList<ConversionLead>> GetByStatusesAsync(
        IReadOnlyCollection<ConversionLeadStatus> statuses, int limit, CancellationToken cancellationToken);

    // #7588 — how many applications came in from each city since a moment, most first. Every lead counts, whatever
    // its state: it is the density aggregate of the coverage map, not a queue (DEC-323 D37-L1).
    Task<IReadOnlyList<ConversionLeadCityCount>> CountByCitySinceAsync(
        DateTimeOffset sinceUtc, int limit, CancellationToken cancellationToken);

    Task AddAsync(ConversionLead lead, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
