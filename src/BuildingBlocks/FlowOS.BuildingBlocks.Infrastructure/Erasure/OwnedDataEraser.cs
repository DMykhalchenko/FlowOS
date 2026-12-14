// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace FlowOS.BuildingBlocks.Infrastructure.Erasure;

public enum OwnerKind
{
    Tenant,
    Person,
}

/// <summary>One DELETE of a plan: a table, the column that names its owner, and (for a child that keeps no owner column of its own) the parent it hangs from.</summary>
public sealed record EraseStep(IEntityType Entity, string Schema, string Table, IReadOnlyList<string> Columns, EraseStep? Parent, string? ChildColumn);

/// <summary>
/// FlowOS#11048, layer 3 — erases every row a tenant, or a person, owns in ONE module's database, driven by the EF model instead of a hand-kept list of tables, so a table added tomorrow is covered the
/// day it exists. "Owns" is the marker the architecture already enforces: a type implementing <see cref="ITenantOwned"/> / <see cref="INullableTenantOwned"/> is a tenant's, one implementing
/// <see cref="IPlatformOwned"/> is a person's. A type that merely carries an id of the other kind in an audit column (DEC-142) is never touched.
/// </summary>
/// <remarks>
/// Rows that hang from an owned row by a foreign key that does not cascade (a child with no owner column of its own) are deleted first, through the parent. Tables are deleted dependents-first.
/// What this is for: the weekly purge of an archived stand generation. It is not a customer-facing erasure (DEC-303) and is never reachable in Production.
/// </remarks>
public static class OwnedDataEraser
{
    private static readonly string[] TenantColumns = ["TenantId", "TenantIdOrNull"];
    private static readonly string[] PersonColumns = ["ActorId", "PlatformActorId"];

    public static IReadOnlyList<EraseStep> Plan(IModel model, OwnerKind kind)
    {
        var roots = new List<EraseStep>();
        foreach (var entity in model.GetEntityTypes())
        {
            if (entity.BaseType is not null || entity.IsOwned() || entity.GetTableName() is not { } table || IsRetained(entity))
                continue;

            var columns = OwnerProperties(entity, kind)
                .Select(p => p.GetColumnName(StoreObjectIdentifier.Table(table, entity.GetSchema())))
                .OfType<string>()
                .ToList();
            if (columns.Count == 0)
                continue;

            roots.Add(new EraseStep(entity, entity.GetSchema() ?? model.GetDefaultSchema() ?? string.Empty, table, columns, null, null));
        }

        var steps = new List<EraseStep>();
        foreach (var root in roots)
            AddWithChildren(root, roots, steps, new HashSet<IEntityType>());

        return Order(steps);
    }

    /// <summary>The entity types that carry an id of the given kind in a mapped column but that the plan does not reach — what the census test names, so a gap is listed rather than silent.</summary>
    public static IReadOnlyList<IEntityType> Unreached(IModel model, OwnerKind kind)
    {
        var plan = Plan(model, kind);
        var reached = new HashSet<IEntityType>(plan.Select(s => s.Entity));
        return model.GetEntityTypes()
            .Where(e => e.BaseType is null && !e.IsOwned() && e.GetTableName() is not null && !reached.Contains(e) && !IsRetained(e))
            .Where(e => e.GetProperties().Any(p => IsKind(p, kind)))
            .ToList();
    }

    // A retained aggregate is a decision made on its own type (RetainedOnErasureAttribute), so the census does not list it as a gap.
    public static bool IsRetained(IEntityType entity) =>
        Attribute.IsDefined(entity.ClrType, typeof(RetainedOnErasureAttribute), inherit: false);

    public static async Task<int> EraseAsync(DbContext db, OwnerKind kind, Guid ownerId, CancellationToken cancellationToken)
    {
        var helper = db.GetService<ISqlGenerationHelper>();
        var total = 0;
        foreach (var step in Plan(db.Model, kind))
        {
            var sql = $"DELETE FROM {Table(helper, step)} WHERE {Predicate(helper, step)}";
            total += await db.Database.ExecuteSqlRawAsync(sql, [ownerId], cancellationToken).ConfigureAwait(false);
        }

        return total;
    }

    private static string Table(ISqlGenerationHelper helper, EraseStep step) =>
        step.Schema.Length == 0 ? helper.DelimitIdentifier(step.Table) : helper.DelimitIdentifier(step.Table, step.Schema);

    private static string Predicate(ISqlGenerationHelper helper, EraseStep step)
    {
        if (step.Parent is null)
            return string.Join(" OR ", step.Columns.Select(c => $"{helper.DelimitIdentifier(c)} = {{0}}"));

        var parentKey = step.Parent.Entity.FindPrimaryKey()!.Properties[0]
            .GetColumnName(StoreObjectIdentifier.Table(step.Parent.Table, step.Parent.Entity.GetSchema()))!;
        return $"{helper.DelimitIdentifier(step.ChildColumn!)} IN (SELECT {helper.DelimitIdentifier(parentKey)} FROM {Table(helper, step.Parent)} WHERE {Predicate(helper, step.Parent)})";
    }

    // The tenant is one column. A person is the column the type's own ActorId names; a type whose ActorId is an alias for a differently-named column (FollowerId, HostActorId, a teacher and a student)
    // is the person in any of its mapped person-id columns — it is a marker type, so those columns are who the row is about, not an audit trail.
    private static IEnumerable<IProperty> OwnerProperties(IEntityType entity, OwnerKind kind)
    {
        var clr = entity.ClrType;
        var owned = kind == OwnerKind.Tenant
            ? typeof(ITenantOwned).IsAssignableFrom(clr) || typeof(INullableTenantOwned).IsAssignableFrom(clr) || clr == typeof(OutboxMessage)
            : typeof(IPlatformOwned).IsAssignableFrom(clr);
        if (!owned)
            return [];

        var names = kind == OwnerKind.Tenant ? TenantColumns : PersonColumns;
        var named = names.Select(entity.FindProperty).FirstOrDefault(p => p is not null && IsKind(p, kind));
        if (named is not null)
            return [named];

        return kind == OwnerKind.Person ? entity.GetProperties().Where(p => IsKind(p, kind)) : [];
    }

    private static bool IsKind(IProperty property, OwnerKind kind)
    {
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        return kind == OwnerKind.Tenant ? type == typeof(TenantId) : type == typeof(PlatformActorId);
    }

    // A child that hangs from an owned row by a single-column foreign key that does not cascade, and keeps no owner column of its own. Followed to any depth; a cycle ends the walk.
    private static void AddWithChildren(EraseStep step, List<EraseStep> roots, List<EraseStep> steps, HashSet<IEntityType> seen)
    {
        steps.Add(step);
        if (!seen.Add(step.Entity))
            return;

        foreach (var fk in step.Entity.GetReferencingForeignKeys())
        {
            var child = fk.DeclaringEntityType;
            if (fk.DeleteBehavior is DeleteBehavior.Cascade or DeleteBehavior.ClientCascade)
                continue;
            if (child.BaseType is not null || child.IsOwned() || child.GetTableName() is not { } table || fk.Properties.Count != 1)
                continue;
            if (roots.Any(r => r.Entity == child) || steps.Any(s => s.Entity == child))
                continue;

            var childColumn = fk.Properties[0].GetColumnName(StoreObjectIdentifier.Table(table, child.GetSchema()));
            if (childColumn is null)
                continue;
            AddWithChildren(new EraseStep(child, child.GetSchema() ?? child.Model.GetDefaultSchema() ?? string.Empty, table, [childColumn], step, childColumn), roots, steps, seen);
        }
    }

    // Dependents before the rows they hang from: a step with a Parent goes before that parent; between roots, a foreign key from one to another puts the declaring side first.
    private static List<EraseStep> Order(List<EraseStep> steps)
    {
        var ordered = new List<EraseStep>();
        var remaining = steps.ToList();
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(s => !remaining.Any(o => o != s && DependsOn(o, s))) ?? remaining[0];
            ordered.Add(next);
            remaining.Remove(next);
        }

        return ordered;
    }

    // `other` must be deleted before `step` when other is a child of step, or declares a foreign key to it.
    private static bool DependsOn(EraseStep other, EraseStep step) =>
        other.Parent == step || other.Entity.GetForeignKeys().Any(fk => fk.PrincipalEntityType == step.Entity && fk.DeclaringEntityType != fk.PrincipalEntityType);
}
