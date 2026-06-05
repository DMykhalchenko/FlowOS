using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerDbContextFactory : IDesignTimeDbContextFactory<PractitionerDbContext>
{
    public PractitionerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=postgres;Password=postgres")
            .Options;

        return new PractitionerDbContext(options);
    }
}
