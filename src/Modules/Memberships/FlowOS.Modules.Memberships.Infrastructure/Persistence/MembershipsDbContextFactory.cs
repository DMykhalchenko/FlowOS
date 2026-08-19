// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

// #3093 — Memberships had no design-time factory, so `dotnet ef migrations add` against this context
// failed with "Unable to create a DbContext" before it could generate anything. Same gap Attendance had
// until #3087, and the same fix: the next person writing a Memberships migration should spend their time
// on the migration.
//
// Design-time only. `migrations add` never opens this connection — the string just has to be well-formed
// enough to build the model. Note the database name is `flowos_platform` here and locally, but `flowos` on
// staging; that discrepancy has already cost someone a wrong-database lookup (Tesseract, #3092).
internal sealed class MembershipsDbContextFactory : IDesignTimeDbContextFactory<MembershipsDbContext>
{
    public MembershipsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new MembershipsDbContext(options);
    }
}
