// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class AdPermissionsClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Visitor = Guid.NewGuid();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Erased = PlatformActorId.New();

    private readonly IAdClickPermissionRepository _permissions = Substitute.For<IAdClickPermissionRepository>();
    private readonly IPendingAdsConversionRepository _pending = Substitute.For<IPendingAdsConversionRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();

    private AdPermissionsClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_permissions).AddSingleton(_profiles).AddSingleton(Substitute.For<ITenantRepository>()).AddSingleton(_pending).AddScoped<RefuseAdClickHandler>();
        return new AdPermissionsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new Clock());
    }

    private static TeacherAdClickPermission Given(PlatformActorId teacher)
    {
        var permission = TeacherAdClickPermission.Of(teacher, Visitor);
        permission.Give(MetaClickMark.FromClick("click", Now), "Mozilla/5.0", Now);
        return permission;
    }

    [Fact]
    public async Task AVisitor_SeesWhoTheyAllowed_ByNameAndTerm_AndNobodyWhoIsGone()
    {
        IReadOnlyList<AdClickPermission> kept = [Given(Teacher), Given(Erased)];
        _permissions.ListCurrentAsync(Visitor, Now, Arg.Any<CancellationToken>()).Returns(kept);
        var profile = PractitionerProfile.Create(Teacher, "Олена");
        _profiles.FindByActorAsync(Teacher, Arg.Any<CancellationToken>()).Returns(profile);

        var rows = await Client().ListAsync(Visitor, CancellationToken.None);

        Assert.Equal(new AdPermissionRow($"teacher:{Teacher.Value:N}", "Олена", Now.AddDays(7)), Assert.Single(rows));
    }

    [Fact]
    public async Task Withdrawing_DeletesThePermissionOfThatRecipientOnly()
    {
        var given = Given(Teacher);
        _permissions.FindAsync(new AdsRecipient.Teacher(Teacher), Visitor, Arg.Any<CancellationToken>()).Returns(given);

        await Client().WithdrawAsync(Visitor, $"teacher:{Teacher.Value:N}", CancellationToken.None);

        _permissions.Received(1).Remove(given);
        await _permissions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARefusalOfMarketing_DeletesWhatWaitsForEveryRecipient()
    {
        var space = new TenantId(Guid.NewGuid());
        var toSpace = SpaceAdClickPermission.Of(space, Visitor);
        toSpace.Give(MetaClickMark.FromClick("click", Now), "Mozilla/5.0", Now);
        var toTeacher = Given(Teacher);
        IReadOnlyList<AdClickPermission> kept = [toSpace, toTeacher];
        _permissions.ListCurrentAsync(Visitor, Now, Arg.Any<CancellationToken>()).Returns(kept);
        _permissions.FindAsync(new AdsRecipient.Space(space), Visitor, Arg.Any<CancellationToken>()).Returns(toSpace);
        _permissions.FindAsync(new AdsRecipient.Teacher(Teacher), Visitor, Arg.Any<CancellationToken>()).Returns(toTeacher);

        await Client().WithdrawAllAsync(Visitor, CancellationToken.None);

        _permissions.Received(1).Remove(toSpace);
        _permissions.Received(1).Remove(toTeacher);
        await _pending.Received(1).DeleteForVisitorAsync(new AdsRecipient.Space(space), Visitor, Arg.Any<CancellationToken>());
        await _pending.Received(1).DeleteForVisitorAsync(new AdsRecipient.Teacher(Teacher), Visitor, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("teacher:")]
    [InlineData("teacher:not-a-guid")]
    [InlineData("studio:00000000000000000000000000000001")]
    public async Task AMalformedRecipient_TouchesNothing(string key)
    {
        await Client().WithdrawAsync(Visitor, key, CancellationToken.None);

        Assert.Empty(_permissions.ReceivedCalls());
    }

    [Fact]
    public void ARecipientKey_ReadsBackAsTheSameRecipient()
    {
        var same = Guid.NewGuid();
        AdsRecipient[] both = [new AdsRecipient.Space(new TenantId(same)), new AdsRecipient.Teacher(new PlatformActorId(same))];

        Assert.Equal(both, both.Select(r => AdsRecipientKey.Parse(AdsRecipientKey.Of(r))));
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
