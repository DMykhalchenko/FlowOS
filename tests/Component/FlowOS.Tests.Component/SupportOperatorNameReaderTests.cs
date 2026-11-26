// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Web.Conversations;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-425 — an operator is shown to a person by their first name only: never a surname, a contact or the id.
public sealed class SupportOperatorNameReaderTests
{
    private static async Task<string?> NameOf(string? profileName)
    {
        var names = Substitute.For<IStudioOwnerNameReader>();
        names.ReadAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(profileName));

        return await new SupportOperatorNameReader(names).ReadFirstNameAsync(PlatformActorId.New(), CancellationToken.None);
    }

    [Theory]
    [InlineData("Данило Михальченко", "Данило")]
    [InlineData("  Олена   Петрівна Коваль ", "Олена")]
    [InlineData("Данило", "Данило")]
    public async Task OnlyTheFirstWordOfTheProfileNameIsReturned(string profile, string expected)
        => Assert.Equal(expected, await NameOf(profile));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AProfileWithNoName_IsNoName(string? profile)
        => Assert.Null(await NameOf(profile));
}
