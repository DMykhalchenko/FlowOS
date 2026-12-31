using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Integration.Web;

// #3753 — every container-backed Web test in this project hand-rolled the same three things: the
// ConnectionStrings map, a per-run data-protection key directory (+ its cleanup), and a Repoint<TContext>
// workaround. Six copies existed before this one; each was a fresh place for the same bug to return.
//
// Kept deliberately internal — this factory is this project's own test infrastructure, not a shared
// artifact other test assemblies should reach for (ScenarioWorld already fills that role for the
// container + migrations half; this only fills the WebApplicationFactory half).
internal abstract class FlowOSWebFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected string ConnectionString { get; } = connectionString;

    // The test host starts no periodic workers or listeners (#13880); a test that waits for delivery asks for the outbox
    // ones. The others would tick against schemas the test never migrated.
    public bool RunsBackgroundWork { get; init; }

    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-web-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.UseSetting("Testing:BackgroundWork", RunsBackgroundWork ? "true" : "false");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(Configuration()));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            ConfigureContexts(services);
            if (RunsBackgroundWork)
                services.RemoveBackgroundWork(typeof(OutboxDrainWorker), typeof(OutboxNotifyListener));
        });
    }

    // Every module's contexts to repoint at the real container, plus any extra config (e.g. Seo:BaseUrl)
    // a specific test needs. Only the contexts actually resolved by the request under test connect.
    protected abstract void ConfigureContexts(IServiceCollection services);

    protected virtual IDictionary<string, string?> AdditionalConfiguration() => new Dictionary<string, string?>();

    // appsettings.json declares every ConnectionStrings:* entry as the empty string, and that empty value
    // outranks a WebApplicationFactory ConfigureAppConfiguration source — so config alone does NOT repoint
    // the contexts, and the first query throws "The ConnectionString property has not been initialized"
    // from deep inside a repository, naming neither configuration nor the test. Re-registering
    // DbContextOptions in ConfigureTestServices (via Repoint, below) is last-writer-wins and settles it;
    // this map only needs to exist so appsettings' empty string isn't the last one read for a module this
    // request never touches.
    private Dictionary<string, string?> Configuration()
    {
        var config = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = ConnectionString,
            ["ConnectionStrings:Attendance"] = ConnectionString,
            ["ConnectionStrings:Booking"] = ConnectionString,
            ["ConnectionStrings:CRM"] = ConnectionString,
            ["ConnectionStrings:ContentHub"] = ConnectionString,
            ["ConnectionStrings:Gamification"] = ConnectionString,
            ["ConnectionStrings:Integrations"] = ConnectionString,
            ["ConnectionStrings:LearningPaths"] = ConnectionString,
            ["ConnectionStrings:Memberships"] = ConnectionString,
            ["ConnectionStrings:Notifications"] = ConnectionString,
            ["ConnectionStrings:Payments"] = ConnectionString,
            ["ConnectionStrings:Scheduling"] = ConnectionString,
            ["ConnectionStrings:Shop"] = ConnectionString,
            ["ConnectionStrings:Telegram"] = ConnectionString,
        };
        foreach (var (key, value) in AdditionalConfiguration())
            config[key] = value;
        return config;
    }

    // Every DbContext the host registered, at the one container — for a test whose requests may reach any module and which
    // does not own the list of modules (#7821). A context nobody resolves never connects.
    protected void RepointEveryRegisteredContext(IServiceCollection services)
    {
        var contexts = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
            .Select(t => t.GetGenericArguments()[0])
            .Where(t => typeof(DbContext).IsAssignableFrom(t))
            .Distinct()
            .ToList();

        var repoint = typeof(FlowOSWebFactory).GetMethod(nameof(Repoint), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (var context in contexts)
            repoint.MakeGenericMethod(context).Invoke(this, [services]);
    }

    protected void Repoint<TContext>(IServiceCollection services) where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.AddDbContext<TContext>(options => options.UseNpgsql(ConnectionString));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}
