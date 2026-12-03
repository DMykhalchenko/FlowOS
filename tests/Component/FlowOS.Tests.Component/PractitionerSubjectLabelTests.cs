// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Billing;
using FlowOS.Web.Platform;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #12039 — a teacher's platform subscription is named by the account's email, else by the teacher's profile name; it reads
/// as a deleted subject only when no live account holds the id. On prod a phone-only teacher granted Pro read «видалений суб'єкт».
/// </summary>
public sealed class PractitionerSubjectLabelTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    private static IActorAddressResolver Account(ActorAccount? account)
    {
        var accounts = Substitute.For<IActorAddressResolver>();
        accounts.FindLiveAccountAsync(Actor, Arg.Any<CancellationToken>()).Returns(account);
        return accounts;
    }

    private static IPractitionerProfileRepository Profile(string? displayName)
    {
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.FindByActorAsync(Actor, Arg.Any<CancellationToken>())
            .Returns(displayName is null ? null : PractitionerProfile.Create(Actor, displayName));
        return profiles;
    }

    [Fact]
    public async Task AnAccountWithAnEmail_IsNamedByTheEmail()
    {
        var label = await PractitionerSubjectLabel.ResolveAsync(Account(new ActorAccount("teacher@example.com")), Profile("Мирослава"), Actor, default);

        Assert.Equal("teacher@example.com", label);
    }

    [Fact]
    public async Task APhoneOnlyAccount_IsNamedByTheTeachersProfileName()
    {
        var label = await PractitionerSubjectLabel.ResolveAsync(Account(new ActorAccount(null)), Profile("Мирослава"), Actor, default);

        Assert.Equal("Мирослава", label);
    }

    [Fact]
    public async Task NoLiveAccount_IsTheDeletedSubject_EvenWhenAProfileSurvives()
    {
        var label = await PractitionerSubjectLabel.ResolveAsync(Account(null), Profile("Мирослава"), Actor, default);

        Assert.Null(label);
    }

    [Fact]
    public async Task AnAccountWithNoEmailAndNoProfile_HasNoLabel()
    {
        var label = await PractitionerSubjectLabel.ResolveAsync(Account(new ActorAccount(null)), Profile(null), Actor, default);

        Assert.Null(label);
    }
}
