// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

// Design-time factory so `dotnet ef migrations` can construct the context without the Web startup project —
// the same pattern every other module already has (Booking/Platform/…). The connection string is used only
// to instantiate the context for model inspection; migrations are generated from OnModelCreating, not the DB.
internal sealed class PaymentsDbContextFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new PaymentsDbContext(options);
    }
}
