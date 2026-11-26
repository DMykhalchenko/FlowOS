// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Platform;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// «Власник» of the studio card (#7555 layer 6): one person, one name — the student profile's first, the practitioner profile's as the fallback, the order of the chat head.
public sealed class StudioOwnerNameReaderTests
{
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private readonly IStudentProfileRepository _students = Substitute.For<IStudentProfileRepository>();
    private readonly IPractitionerProfileRepository _practitioners = Substitute.For<IPractitionerProfileRepository>();

    private StudioOwnerNameReader Reader() => new(_students, _practitioners);

    private void Student(string? name) =>
        _students.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(name is null ? null : StudentProfile.Provision(Person, name)));

    private void Practitioner(string? name) =>
        _practitioners.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PractitionerProfile>>(name is null ? [] : [PractitionerProfile.Create(Person, name)]));

    [Fact]
    public async Task TheStudentProfilesName_WinsOverThePractitionersOne()
    {
        Student("Остап Гнатів");
        Practitioner("Остап Викладач");

        Assert.Equal("Остап Гнатів", await Reader().ReadAsync(Person, CancellationToken.None));
    }

    [Fact]
    public async Task WithNoStudentProfile_ThePractitionersNameIsTheFallback()
    {
        Student(null);
        Practitioner("Остап Викладач");

        Assert.Equal("Остап Викладач", await Reader().ReadAsync(Person, CancellationToken.None));
    }

    [Fact]
    public async Task APersonWithNeitherProfile_HasNoName()
    {
        Student(null);
        Practitioner(null);

        Assert.Null(await Reader().ReadAsync(Person, CancellationToken.None));
    }
}
