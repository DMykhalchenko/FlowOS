// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Integration.Web;

// The recipe of MembershipsAuthWebFactory for any one store: the module's DbContext on an in-memory database, and the header-driven principal
// (MembershipsAuthHandler: user, role and tenant from headers) so one host serves a Host of studio A and a Host of studio B.
public abstract class InMemoryStoreAuthWebFactory<TContext> : IntegrationsAdminWebFactory
    where TContext : DbContext
{
    private readonly string _database = typeof(TContext).Name + "-" + Guid.NewGuid().ToString("N");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            foreach (var d in services.Where(d => d.ServiceType == typeof(TContext)
                         || d.ServiceType == typeof(DbContextOptions<TContext>)
                         || d.ServiceType == typeof(DbContextOptions)).ToList())
                services.Remove(d);
            services.AddDbContext<TContext>(o => o
                .UseInMemoryDatabase(_database)
                .UseInternalServiceProvider(inMemoryProvider));

            services.AddAuthentication(MembershipsAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, MembershipsAuthHandler>(MembershipsAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = MembershipsAuthHandler.SchemeName;
                options.DefaultChallengeScheme = MembershipsAuthHandler.SchemeName;
                options.DefaultScheme = MembershipsAuthHandler.SchemeName;
            });
        });
    }
}
