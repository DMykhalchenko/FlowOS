// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

// #3087 — every other module has had one of these; Attendance did not, so `dotnet ef migrations add`
// against this context failed with "Unable to create a DbContext" and the next person would have
// rediscovered that instead of writing their migration. Design-time only: the connection string is never
// opened by `migrations add`, it only has to be well-formed enough to build the model.
internal sealed class AttendanceDbContextFactory : IDesignTimeDbContextFactory<AttendanceDbContext>
{
    public AttendanceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new AttendanceDbContext(options);
    }
}
