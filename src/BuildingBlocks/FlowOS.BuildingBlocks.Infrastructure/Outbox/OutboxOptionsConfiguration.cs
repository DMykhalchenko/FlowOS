// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Attaches the outbox interceptor to EVERY DbContext, from ONE registration.
//
// The alternative was to add `.AddInterceptors(...)` to each of the 16 `AddDbContext` calls — which
// is 16 places to add it and, more to the point, 16 places for the 17th context to be born without
// it. A context that silently skips the drain would raise events into the void exactly as the whole
// codebase did before ADR-0015, and nothing would fail: the events would simply not be there.
//
// Registered open-generic (`IDbContextOptionsConfiguration<>` → this), so a new DbContext is
// covered the moment it exists, without anyone remembering anything.
public sealed class OutboxOptionsConfiguration<TContext> : IDbContextOptionsConfiguration<TContext>
    where TContext : DbContext
{
    private readonly DomainEventOutboxInterceptor _interceptor;

    public OutboxOptionsConfiguration(DomainEventOutboxInterceptor interceptor) => _interceptor = interceptor;

    public void Configure(IServiceProvider serviceProvider, DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(_interceptor);
}
