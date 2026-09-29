// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Compliance.Domain;

public sealed class PlatformContactDisclosureTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Record_CarriesViewerAndStudent()
    {
        var viewer = AnActor();
        var student = AnActor();

        var disclosure = PlatformContactDisclosure.Record(viewer, student);

        Assert.Equal(viewer, disclosure.ActorId);
        Assert.Equal(student, disclosure.StudentActorId);
    }

    [Fact]
    public void Record_NeverKeysOnAContactValueOrATenant()
    {
        // Deferred Controls rule #3 — the record keys on the viewer + student actor, never on the
        // contact value, so nothing here may key on the contact shown. DEC-153 also forbids a
        // TenantId (neither party has one), which PlatformScopeInvariantTests enforces structurally
        // across every IPlatformOwned type; this asserts the same fact locally to this aggregate.
        var members = typeof(PlatformContactDisclosure).GetProperties();
        Assert.DoesNotContain(members, m => m.Name.Contains("Contact", StringComparison.Ordinal));
        Assert.DoesNotContain(members, m => m.PropertyType == typeof(TenantId));
    }

    [Fact]
    public void Record_StampsDisclosedAtNow()
    {
        var before = DateTimeOffset.UtcNow;
        var disclosure = PlatformContactDisclosure.Record(AnActor(), AnActor());
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(disclosure.DisclosedAt, before, after);
    }

    [Fact]
    public void IsPlatformOwned_AndExposesViewerAsActorId()
    {
        Assert.IsAssignableFrom<IPlatformOwned>(PlatformContactDisclosure.Record(AnActor(), AnActor()));
    }

    [Fact]
    public void Record_RequiresBothActors()
    {
        // PlatformActorId is a non-nullable value type — there is no way to call Record with a missing
        // viewer or student. Asserted here as the structural fact that backs rule #4 (a refusal writes
        // nothing): the only public entry point is Record(PlatformActorId, PlatformActorId), so a
        // caller that got no data back from its read has no overload that accepts less than both.
        var recordMethods = typeof(PlatformContactDisclosure)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == nameof(PlatformContactDisclosure.Record))
            .ToList();

        var method = Assert.Single(recordMethods);
        Assert.Equal(2, method.GetParameters().Length);
        Assert.All(method.GetParameters(), p => Assert.Equal(typeof(PlatformActorId), p.ParameterType));
    }

    [Fact]
    public void NoPublicConstructor_OnlyRecordFactory()
    {
        // The only way to obtain an instance is the Record(...) factory — no public constructor
        // exists, so nothing (including a refused/null read) can construct a row without going
        // through the one method that requires both actors.
        var publicConstructors = typeof(PlatformContactDisclosure)
            .GetConstructors(BindingFlags.Public | BindingFlags.Instance);

        Assert.Empty(publicConstructors);
    }
}
