// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 layer 2 — the client of the sheet «Конверсії реклами» over the real handlers: a space's call reaches only the space's row, a teacher's only their own, and the flag closes the reading and the connecting but not the disconnecting.
public sealed class AdsConversionsClientTests
{
    private const string Dataset = "1234567890123456";
    private static readonly PlatformActorId Person = new(Guid.NewGuid());
    private static readonly TenantId Space = TenantId.New();
    private static readonly AdsConversionsOwner AsSpace = new(Person, Space);
    private static readonly AdsConversionsOwner AsTeacher = new(Person);

    private static (AdsConversionsClient Client, IAdsConversionConnectionRepository Store) Build(bool flagOn = true)
    {
        SpaceAdsConversionConnection? space = null;
        TeacherAdsConversionConnection? teacher = null;
        var store = Substitute.For<IAdsConversionConnectionRepository>();
        store.FindForSpaceAsync(Space, Arg.Any<CancellationToken>()).Returns(_ => space);
        store.FindForTeacherAsync(Person, Arg.Any<CancellationToken>()).Returns(_ => teacher);
        store.TrySaveChangesAsync(Arg.Any<CancellationToken>()).Returns(true);
        store.When(s => s.Add(Arg.Any<AdsConversionConnection>())).Do(c =>
        {
            space = c.Arg<AdsConversionConnection>() as SpaceAdsConversionConnection ?? space;
            teacher = c.Arg<AdsConversionConnection>() as TeacherAdsConversionConnection ?? teacher;
        });

        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Person, Space, Arg.Any<CancellationToken>()).Returns(true);
        var meta = Substitute.For<IMetaConversionsApi>();
        meta.CheckTokenAsync(Arg.Any<MetaDatasetId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(MetaTokenCheck.Accepted);
        var spaceKey = Substitute.For<ICredentialEncryptionService>();
        spaceKey.Encrypt(Arg.Any<string>(), Arg.Any<TenantId>()).Returns("space-cipher");
        var personKey = Substitute.For<IPersonCredentialEncryptionService>();
        personKey.Encrypt(Arg.Any<string>(), Arg.Any<PlatformActorId>()).Returns("person-cipher");

        var services = new ServiceCollection();
        services.AddSingleton(store).AddSingleton(authority).AddSingleton(meta).AddSingleton(spaceKey).AddSingleton(personKey);
        services.AddScoped<AdsConversionTokenGate>();
        services.AddScoped<GetSpaceAdsConversionsHandler>();
        services.AddScoped<GetTeacherAdsConversionsHandler>();
        services.AddScoped<ConnectSpaceAdsConversionsHandler>();
        services.AddScoped<ConnectTeacherAdsConversionsHandler>();
        services.AddScoped<DisconnectSpaceAdsConversionsHandler>();
        services.AddScoped<DisconnectTeacherAdsConversionsHandler>();

        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsAdsConversions) : new OnlyReleaseFlagGate();
        return (new AdsConversionsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate, TimeProvider.System), store);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConnectingOneOwner_LeavesTheOtherNotConnected(bool asSpace)
    {
        var (client, _) = Build();
        var (mine, other) = asSpace ? (AsSpace, AsTeacher) : (AsTeacher, AsSpace);

        await client.ConnectAsync(mine, Dataset, "EAAB", CancellationToken.None);

        Assert.Equal((true, Dataset), await State(mine));
        Assert.Equal((false, null), await State(other));

        await client.DisconnectAsync(mine, CancellationToken.None);
        Assert.Equal((false, null), await State(mine));

        async Task<(bool, string?)> State(AdsConversionsOwner owner)
        {
            var view = await client.GetAsync(owner, CancellationToken.None);
            return (view!.IsConnected, view.DatasetId);
        }
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsReadOrConnected_ButATokenCanStillBeRemoved()
    {
        var (client, store) = Build(flagOn: false);
        var live = SpaceAdsConversionConnection.For(Space);
        live.Connect(MetaDatasetId.Parse(Dataset), "space-cipher", AcceptedProcessingTerms.Accept(1, Person.Value, DateTimeOffset.UnixEpoch), DateTimeOffset.UnixEpoch);
        store.Add(live);

        Assert.False(client.IsEnabled);
        Assert.Null(await client.GetAsync(AsSpace, CancellationToken.None));
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConnectAsync(AsTeacher, Dataset, "EAAB", CancellationToken.None));
        Assert.Equal(DomainErrorCodes.AdsConversions.NotAllowed, refusal.Message);

        await client.DisconnectAsync(AsSpace, CancellationToken.None);
        Assert.False(live.IsConnected);
    }
}
