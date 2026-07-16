using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

public interface IConversionLeadRepository
{
    // Dedupe lookup for the (Email, City) idempotency rule — a double-submit must not create a duplicate lead.
    Task<ConversionLead?> FindByEmailAndCityAsync(Email email, string city, CancellationToken cancellationToken);
    Task AddAsync(ConversionLead lead, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
