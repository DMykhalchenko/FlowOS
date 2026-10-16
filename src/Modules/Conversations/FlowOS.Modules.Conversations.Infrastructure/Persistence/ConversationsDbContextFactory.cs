// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

// Design-time factory so `dotnet ef migrations` can construct the context without the Web startup project — the same pattern every
// other module has. The connection string only instantiates the context for model inspection; migrations are generated from
// OnModelCreating, not the database.
internal sealed class ConversationsDbContextFactory : IDesignTimeDbContextFactory<ConversationsDbContext>
{
    public ConversationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ConversationsDbContext>()
            .UseNpgsql("Host=localhost;Database=flowos_platform;Username=flowos;Password=flowos_dev")
            .Options;

        return new ConversationsDbContext(options);
    }
}
