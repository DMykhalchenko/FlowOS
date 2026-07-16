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
        => _db.ConversionLeads.FirstOrDefaultAsync(l => l.Email == email && l.City == city, cancellationToken);

    public Task AddAsync(ConversionLead lead, CancellationToken cancellationToken)
    {
        _db.ConversionLeads.Add(lead);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
