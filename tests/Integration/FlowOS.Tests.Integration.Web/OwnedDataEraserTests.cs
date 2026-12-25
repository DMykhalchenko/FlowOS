// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Erasure;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

internal sealed class ProbeParent : ITenantOwned
{
    public Guid Id { get; set; }
    public TenantId TenantId { get; set; }
}

// Owns no tenant column of its own and hangs from the parent by a foreign key that does NOT cascade — the shape the eraser follows through the parent.
internal sealed class ProbeChild
{
    public Guid Id { get; set; }
    public Guid ParentId { get; set; }
}

internal sealed class ProbeNote : INullableTenantOwned
{
    public Guid Id { get; set; }
    public TenantId? TenantId { get; set; }
}

internal sealed class ProbePerson : IPlatformOwned
{
    public Guid Id { get; set; }
    public PlatformActorId ActorId { get; set; }
}

// Carries a person's id in an AUDIT column and no ownership marker (DEC-142): erasing the person must not take this row.
internal sealed class ProbeAudit
{
    public Guid Id { get; set; }
    public PlatformActorId? LastActedBy { get; set; }
}

internal sealed class EraseProbeContext(DbContextOptions<EraseProbeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("probe");
        b.Entity<ProbeParent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.TenantId).HasConversion(v => v.Value, v => new TenantId(v));
        });
        b.Entity<ProbeChild>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne<ProbeParent>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProbeNote>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.TenantId).HasConversion(v => v.HasValue ? v.Value.Value : (Guid?)null, v => v.HasValue ? new TenantId(v.Value) : (TenantId?)null);
        });
        b.Entity<ProbePerson>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.ActorId).HasConversion(v => v.Value, v => new PlatformActorId(v));
        });
        b.Entity<ProbeAudit>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.LastActedBy).HasConversion(v => v.HasValue ? v.Value.Value : (Guid?)null, v => v.HasValue ? new PlatformActorId(v.Value) : (PlatformActorId?)null);
        });
    }
}

// FlowOS#11048, layer 3 — the generic eraser, on a real Postgres. A probe model carries every shape the plan has to meet: an owned row, a child that hangs from it by a foreign key that does not
// cascade, a nullable-tenant row, a person's row, and an audit column that names a person without owning anything. Each assertion is paired with the row that must survive it.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class OwnedDataEraserTests : IAsyncLifetime
{
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_erase_probe_" + Guid.NewGuid().ToString("N");
    private EraseProbeContext _db = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _db = new EraseProbeContext(new DbContextOptionsBuilder<EraseProbeContext>().UseNpgsql(_postgres.GetConnectionString(_databaseName)).Options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ATenantsRowsAreErased_ThroughTheParentForAChildWithNoOwnerColumn_AndAnotherTenantsAreNot()
    {
        var mine = TenantId.New();
        var other = TenantId.New();
        var myParent = new ProbeParent { Id = Guid.NewGuid(), TenantId = mine };
        var otherParent = new ProbeParent { Id = Guid.NewGuid(), TenantId = other };
        _db.AddRange(
            myParent, otherParent,
            new ProbeChild { Id = Guid.NewGuid(), ParentId = myParent.Id }, new ProbeChild { Id = Guid.NewGuid(), ParentId = otherParent.Id },
            new ProbeNote { Id = Guid.NewGuid(), TenantId = mine }, new ProbeNote { Id = Guid.NewGuid(), TenantId = other }, new ProbeNote { Id = Guid.NewGuid(), TenantId = null });
        await _db.SaveChangesAsync();

        // The control: the foreign key really does refuse a plain delete of the parent, so the child step is what makes the erase possible.
        await Assert.ThrowsAnyAsync<Exception>(() => _db.Database.ExecuteSqlRawAsync("DELETE FROM probe.\"ProbeParent\" WHERE \"TenantId\" = {0}", mine.Value));

        var rows = await OwnedDataEraser.EraseAsync(_db, OwnerKind.Tenant, mine.Value, CancellationToken.None);

        Assert.Equal(3, rows);
        Assert.Equal(1, await _db.Set<ProbeParent>().CountAsync(p => p.TenantId == other));
        Assert.Equal(0, await _db.Set<ProbeParent>().CountAsync(p => p.TenantId == mine));
        Assert.Equal(1, await _db.Set<ProbeChild>().CountAsync(c => c.ParentId == otherParent.Id));
        Assert.Equal(1, await _db.Set<ProbeChild>().CountAsync());
        Assert.Equal(1, await _db.Set<ProbeNote>().CountAsync(n => n.TenantId == other));
        Assert.Equal(1, await _db.Set<ProbeNote>().CountAsync(n => n.TenantId == null));
    }

    [Fact]
    public async Task APersonsRowsAreErased_ButARowThatOnlyNamesThemInAnAuditColumnIsKept()
    {
        var person = Guid.NewGuid();
        _db.AddRange(
            new ProbePerson { Id = Guid.NewGuid(), ActorId = new PlatformActorId(person) },
            new ProbePerson { Id = Guid.NewGuid(), ActorId = new PlatformActorId(Guid.NewGuid()) },
            new ProbeAudit { Id = Guid.NewGuid(), LastActedBy = new PlatformActorId(person) });
        await _db.SaveChangesAsync();
        var audits = await _db.Set<ProbeAudit>().CountAsync();

        var rows = await OwnedDataEraser.EraseAsync(_db, OwnerKind.Person, person, CancellationToken.None);

        Assert.Equal(1, rows);
        Assert.Equal(0, await _db.Set<ProbePerson>().CountAsync(p => p.ActorId == new PlatformActorId(person)));
        Assert.True(await _db.Set<ProbePerson>().AnyAsync());
        Assert.Equal(audits, await _db.Set<ProbeAudit>().CountAsync());
    }

    [Fact]
    public void ThePlanDeletesAChildBeforeItsParent()
    {
        var plan = OwnedDataEraser.Plan(_db.Model, OwnerKind.Tenant);

        var child = plan.ToList().FindIndex(s => s.Entity.ClrType == typeof(ProbeChild));
        var parent = plan.ToList().FindIndex(s => s.Entity.ClrType == typeof(ProbeParent));
        Assert.True(child >= 0 && parent >= 0 && child < parent);
        Assert.DoesNotContain(plan, s => s.Entity.ClrType == typeof(ProbeAudit));
    }
}
