// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Infrastructure;

// The disciplines jsonb gained ★ / year / credential (#9311): rows written before it must read as before.
// The converter is read off the real model, so this covers what EF actually runs.
public sealed class PractitionerDisciplinesConversionTests
{
    private static ValueConverter Converter()
    {
        using var ctx = new PractitionerDbContext(new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options);
        return ctx.Model.FindEntityType(typeof(PractitionerProfile))!.FindProperty(nameof(PractitionerProfile.Disciplines))!.GetValueConverter()!;
    }

    [Fact]
    public void ARowWrittenBeforeTheDetail_ReadsWithNoDetail()
    {
        var restored = (IReadOnlyCollection<PractitionerDiscipline>)Converter().ConvertFromProvider(
            """[{"Name":"Hatha","Category":"Earth","Element":"Earth"}]""")!;

        var d = Assert.Single(restored);
        Assert.False(d.IsMain);
        Assert.Null(d.SinceYear);
        Assert.Null(d.Credential);
    }

    [Fact]
    public void TheDetail_RoundTrips()
    {
        var converter = Converter();
        IReadOnlyCollection<PractitionerDiscipline> disciplines =
            [new("Vinyasa", "Wood", DisciplineElement.Wood, true, 2012, "RYT 500"), new("Акройога", "movement-body", DisciplineElement.Earth, isOwn: true)];

        var restored = (IReadOnlyCollection<PractitionerDiscipline>)converter.ConvertFromProvider(converter.ConvertToProvider(disciplines)!)!;

        Assert.Equal(2, restored.Count);
        var d = restored.First();
        Assert.True(d.IsMain);
        Assert.Equal(2012, d.SinceYear);
        Assert.Equal("RYT 500", d.Credential);
        Assert.False(d.IsOwn);
        Assert.True(restored.Last().IsOwn);
    }

    private static ValueConverter AudiencesConverter()
    {
        using var ctx = new PractitionerDbContext(new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options);
        return ctx.Model.FindEntityType(typeof(PractitionerProfile))!.FindProperty(nameof(PractitionerProfile.Audiences))!.GetValueConverter()!;
    }

    [Fact]
    public void TheAudiences_RoundTripAsAJsonArray_AndAnEmptyOneReadsEmpty()
    {
        var converter = AudiencesConverter();
        IReadOnlyCollection<string> keys = ["audience.beginners", "audience.teens"];

        var json = (string)converter.ConvertToProvider(keys)!;
        var restored = (IReadOnlyCollection<string>)converter.ConvertFromProvider(json)!;

        Assert.Equal(keys, restored);
        Assert.Empty((IReadOnlyCollection<string>)converter.ConvertFromProvider("[]")!);
    }
}
