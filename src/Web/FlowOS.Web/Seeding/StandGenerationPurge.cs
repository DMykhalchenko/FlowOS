// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Erasure;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 3 (D4b) — the purge of archived stand generations. A reset (layer 2) only HIDES the old generation under tombstone names: a space slug `old-<generation>-<slug>` and an account
// user name `old-<generation>-<id>`. This is what removes them for good, and the rows they own in every module, once the generation is old enough that nobody can still want it back (the owner:
// «recoverable until the purge (a day after the archive, #12864): un-hide, nothing more»).
//
// What is touched is decided by the tombstone alone: a slug or a user name of exactly that shape, whose generation is older than the cutoff. A real studio, a real person who deleted their account
// (`released-…`) and a generation archived a moment ago are never matched, and the rows removed are those an archived space or account OWNS (OwnedDataEraser), nothing that merely names it.
internal sealed partial class StandGenerationPurge
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private readonly IServiceProvider _services;
    private readonly bool _isProduction;
    private readonly TimeProvider _clock;
    private readonly ILogger<StandGenerationPurge> _logger;

    public StandGenerationPurge(IServiceProvider services, Microsoft.Extensions.Hosting.IHostEnvironment environment, TimeProvider clock, ILogger<StandGenerationPurge> logger)
    {
        _services = services;
        _isProduction = environment.IsProduction();
        _clock = clock;
        _logger = logger;
    }

    [GeneratedRegex(@"^old-(?<generation>\d{14})-.+$", RegexOptions.CultureInvariant)]
    private static partial Regex TombstoneShape();

    internal static bool TryGeneration(string? tombstone, out DateTimeOffset archivedAt)
    {
        archivedAt = default;
        if (tombstone is null || TombstoneShape().Match(tombstone) is not { Success: true } match)
            return false;

        return DateTimeOffset.TryParseExact(
            match.Groups["generation"].Value, "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out archivedAt);
    }

    // An assembly is loaded when its first type is used, so the ones already in the AppDomain are not every module: a purge that walked them would skip a module that happened not to be touched yet. The
    // host references every module's infrastructure, so loading what the host references is the complete set.
    private static IEnumerable<System.Reflection.Assembly> FlowOsAssemblies()
    {
        var found = new Dictionary<string, System.Reflection.Assembly>(StringComparer.Ordinal);
        foreach (var name in typeof(StandGenerationPurge).Assembly.GetReferencedAssemblies().Where(n => n.Name?.StartsWith("FlowOS.", StringComparison.Ordinal) == true))
            found[name.Name!] = System.Reflection.Assembly.Load(name);
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name?.StartsWith("FlowOS.", StringComparison.Ordinal) == true))
            found.TryAdd(loaded.GetName().Name!, loaded);
        return found.Values;
    }

    internal static Type[] ModuleContexts() =>
        [.. FlowOsAssemblies()
            .SelectMany(a => { try { return a.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { return e.Types.OfType<Type>(); } })
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(DbContext).IsAssignableFrom(t) && t.Name.EndsWith("DbContext", StringComparison.Ordinal))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)];

    public async Task<StandPurgeResult> PurgeAsync(CancellationToken cancellationToken)
    {
        if (_isProduction)
            throw new InvalidOperationException("stand.forbidden_in_production");

        var cutoff = _clock.GetUtcNow() - Retention;
        var platform = _services.GetRequiredService<PlatformDbContext>();
        var users = _services.GetRequiredService<UserManager<FlowOSUser>>();

        var tenantIds = (await platform.Tenants.Where(t => t.Slug.StartsWith("old-")).Select(t => new { t.Id, t.Slug }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(t => TryGeneration(t.Slug, out var at) && at <= cutoff)
            .Select(t => t.Id)
            .ToList();
        var accounts = (await users.Users.Where(u => u.NormalizedUserName != null && u.NormalizedUserName.StartsWith("OLD-")).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Where(u => u.IsDeleted && TryGeneration(u.UserName?.ToLowerInvariant(), out var at) && at <= cutoff)
            .ToList();

        var rows = 0;
        foreach (var tenant in tenantIds)
        {
            rows += await EraseEverywhereAsync(OwnerKind.Tenant, tenant.Value, cancellationToken).ConfigureAwait(false);
            rows += await platform.Tenants.Where(t => t.Id == tenant).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var account in accounts)
        {
            rows += await EraseEverywhereAsync(OwnerKind.Person, account.Id, cancellationToken).ConfigureAwait(false);
            rows += await UnlinkClientsAsync(account.Id, cancellationToken).ConfigureAwait(false);
            var deleted = await users.DeleteAsync(account).ConfigureAwait(false);
            if (!deleted.Succeeded)
                throw new InvalidOperationException("stand.account_not_purged");
            rows++;
        }

        // The worker asks every hour (#12864); a run that found nothing is not worth a line an hour.
        _logger.Log(tenantIds.Count + accounts.Count == 0 ? LogLevel.Debug : LogLevel.Information,
            "Stand purge: {Spaces} archived space(s) and {Accounts} archived account(s) older than {Cutoff:o} erased, {Rows} row(s) in all", tenantIds.Count, accounts.Count, cutoff, rows);
        return new StandPurgeResult(tenantIds.Count, accounts.Count, rows);
    }

    // #12864 — a studio's client is a studio's record, not the person's, so the person's erasure leaves it linked to an actor that no longer exists, and that link refuses the same e-mail under a new account (#12862).
    // The record stays (name, history, consents); only the link to the purged actor goes, and it is made again by the next booking.
    private async Task<int> UnlinkClientsAsync(Guid actorId, CancellationToken cancellationToken) =>
        await _services.GetRequiredService<CrmDbContext>().Database
            .ExecuteSqlInterpolatedAsync($"UPDATE crm.clients SET linked_actor_id = NULL WHERE linked_actor_id = {actorId}", cancellationToken).ConfigureAwait(false);

    private async Task<int> EraseEverywhereAsync(OwnerKind kind, Guid owner, CancellationToken cancellationToken)
    {
        var rows = 0;
        foreach (var contextType in ModuleContexts())
        {
            if (_services.GetService(contextType) is not DbContext db)
                continue;
            rows += await OwnedDataEraser.EraseAsync(db, kind, owner, cancellationToken).ConfigureAwait(false);
        }

        return rows;
    }
}

internal sealed record StandPurgeResult(int Spaces, int Accounts, int Rows);
