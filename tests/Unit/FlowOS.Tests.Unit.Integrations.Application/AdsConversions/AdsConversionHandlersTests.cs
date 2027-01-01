// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.AdsConversions;

// #13976 layer 2 — connecting, replacing and disconnecting a Meta dataset, for a space and for a teacher.
public sealed class AdsConversionHandlersTests
{
    private const string Dataset = "1234567890123456";
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Owner = new(Guid.NewGuid());
    private static readonly PlatformActorId Stranger = new(Guid.NewGuid());

    private sealed class Store : IAdsConversionConnectionRepository
    {
        public List<SpaceAdsConversionConnection> Spaces { get; } = [];
        public List<TeacherAdsConversionConnection> Teachers { get; } = [];
        public int Saves { get; private set; }
        public bool Lost { get; init; }

        public Task<SpaceAdsConversionConnection?> FindForSpaceAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(Spaces.Find(c => c.TenantId == tenantId));
        public Task<TeacherAdsConversionConnection?> FindForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(Teachers.Find(c => c.ActorId == actorId));
        public Task<AdsConversionConnection?> ReadAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RecordEventAsync(AdsRecipient recipient, string datasetId, DateTimeOffset at, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.CompletedTask;

        public void Add(AdsConversionConnection connection)
        {
            if (connection is SpaceAdsConversionConnection space)
                Spaces.Add(space);
            else
                Teachers.Add((TeacherAdsConversionConnection)connection);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.FromResult(!Lost);
        }
    }

    private static IMetaConversionsApi Meta(MetaTokenCheck answer = MetaTokenCheck.Accepted)
    {
        var api = Substitute.For<IMetaConversionsApi>();
        api.CheckTokenAsync(Arg.Any<MetaDatasetId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer);
        return api;
    }

    private static ISpaceAuthority Authority()
    {
        var authority = Substitute.For<ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Owner, Space, Arg.Any<CancellationToken>()).Returns(true);
        return authority;
    }

    private static Task ConnectSpace(Store store, IMetaConversionsApi? api = null, string? dataset = Dataset, string? token = "EAABnew", PlatformActorId? by = null)
    {
        var encryption = Substitute.For<ICredentialEncryptionService>();
        encryption.Encrypt(Arg.Any<string>(), Space).Returns(c => $"space-cipher({c.Arg<string>()})");
        return new ConnectSpaceAdsConversionsHandler(store, Authority(), new AdsConversionTokenGate(api ?? Meta()), encryption)
            .HandleAsync(new ConnectSpaceAdsConversionsCommand(Space, by ?? Owner, dataset, token, Now), CancellationToken.None);
    }

    private static Task ConnectTeacher(Store store, IMetaConversionsApi? api = null, string? token = "EAABnew")
    {
        var encryption = Substitute.For<IPersonCredentialEncryptionService>();
        encryption.Encrypt(Arg.Any<string>(), Owner).Returns(c => $"person-cipher({c.Arg<string>()})");
        return new ConnectTeacherAdsConversionsHandler(store, new AdsConversionTokenGate(api ?? Meta()), encryption)
            .HandleAsync(new ConnectTeacherAdsConversionsCommand(Owner, Dataset, token, Now), CancellationToken.None);
    }

    private static async Task Refuses(string code, Func<Task> act) => Assert.Equal(code, (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message);

    [Fact]
    public async Task ASpaceConnects_WithTheTokenEncryptedForIt_AndTheTermsAcceptedByThePersonWhoPressed()
    {
        var store = new Store();

        await ConnectSpace(store, token: "  EAABnew \n");

        var row = Assert.Single(store.Spaces);
        Assert.Equal(Dataset, row.DatasetId);
        Assert.Equal("space-cipher(EAABnew)", row.AccessTokenRef);
        Assert.Equal((AdsConversionTerms.CurrentVersion, Now, Owner.Value), (row.TermsVersion, row.TermsAcceptedAt, row.TermsAcceptedByUserId));
        Assert.Empty(store.Teachers);
    }

    [Fact]
    public async Task ATeacherConnects_TheirOwnRow_WithTheirOwnKey()
    {
        var store = new Store();

        await ConnectTeacher(store);

        Assert.Equal("person-cipher(EAABnew)", Assert.Single(store.Teachers).AccessTokenRef);
        Assert.Empty(store.Spaces);
    }

    [Fact]
    public async Task ConnectingAgain_ReplacesTheTokenInTheSameRow()
    {
        var store = new Store();
        await ConnectSpace(store, token: "EAABold");

        await ConnectSpace(store, dataset: "777", token: "EAABnew");

        var row = Assert.Single(store.Spaces);
        Assert.Equal(("777", "space-cipher(EAABnew)"), (row.DatasetId, row.AccessTokenRef));
    }

    [Theory]
    [InlineData(MetaTokenCheck.Refused, DomainErrorCodes.AdsConversions.TokenRefused)]
    [InlineData(MetaTokenCheck.Unreachable, DomainErrorCodes.AdsConversions.MetaUnreachable)]
    public async Task ATokenMetaDidNotAccept_IsNotStored_AndALiveConnectionKeepsItsOldOne(MetaTokenCheck answer, string code)
    {
        var fresh = new Store();
        await Refuses(code, () => ConnectSpace(fresh, Meta(answer)));
        await Refuses(code, () => ConnectTeacher(fresh, Meta(answer)));
        Assert.Empty(fresh.Spaces);
        Assert.Empty(fresh.Teachers);

        var live = new Store();
        await ConnectSpace(live, token: "EAABold");
        await Refuses(code, () => ConnectSpace(live, Meta(answer)));
        Assert.Equal("space-cipher(EAABold)", live.Spaces.Single().AccessTokenRef);
    }

    [Fact]
    public async Task AnInconclusiveAnswer_ConnectsAnyway()
    {
        var store = new Store();
        await ConnectSpace(store, Meta(MetaTokenCheck.Inconclusive));
        Assert.True(store.Spaces.Single().IsConnected);
    }

    [Theory]
    [InlineData("12a", "EAAB", DomainErrorCodes.AdsConversions.DatasetIdInvalid)]
    [InlineData(null, "EAAB", DomainErrorCodes.AdsConversions.DatasetIdInvalid)]
    [InlineData(Dataset, " ", DomainErrorCodes.AdsConversions.TokenRequired)]
    [InlineData(Dataset, null, DomainErrorCodes.AdsConversions.TokenRequired)]
    [InlineData(Dataset, "EAAB\r\nX-Header: 1", DomainErrorCodes.AdsConversions.TokenRefused)]
    [InlineData(Dataset, "EAABтокен", DomainErrorCodes.AdsConversions.TokenRefused)]
    public async Task InputThatCannotBeRight_NeverReachesMeta(string? dataset, string? token, string code)
    {
        var api = Meta();
        await Refuses(code, () => ConnectSpace(new Store(), api, dataset, token));
        await api.DidNotReceiveWithAnyArgs().CheckTokenAsync(default, default!, default);
    }

    [Fact]
    public async Task AStrangerNeitherReadsNorConnectsNorDisconnectsASpace_AndMetaIsNotAsked()
    {
        var store = new Store();
        await ConnectSpace(store);
        var api = Meta();

        Assert.Null(await new GetSpaceAdsConversionsHandler(store, Authority()).HandleAsync(new GetSpaceAdsConversionsQuery(Space, Stranger), CancellationToken.None));
        await Refuses(DomainErrorCodes.AdsConversions.NotAllowed, () => ConnectSpace(store, api, by: Stranger));
        await Refuses(DomainErrorCodes.AdsConversions.NotAllowed, () => new DisconnectSpaceAdsConversionsHandler(store, Authority()).HandleAsync(new DisconnectSpaceAdsConversionsCommand(Space, Stranger, Now), CancellationToken.None));

        await api.DidNotReceiveWithAnyArgs().CheckTokenAsync(default, default!, default);
        Assert.True(store.Spaces.Single().IsConnected);
    }

    [Fact]
    public async Task ALostRace_IsSaidInWords_NotAsADatabaseError()
    {
        await Refuses(DomainErrorCodes.AdsConversions.ChangedMeanwhile, () => ConnectSpace(new Store { Lost = true }));
        await Refuses(DomainErrorCodes.AdsConversions.ChangedMeanwhile, () => ConnectTeacher(new Store { Lost = true }));
    }

    [Fact]
    public async Task Disconnecting_DropsTheToken_AndTheViewSaysNotConnected()
    {
        var store = new Store();
        await ConnectSpace(store);
        await ConnectTeacher(store);
        var readSpace = new GetSpaceAdsConversionsHandler(store, Authority());
        var readTeacher = new GetTeacherAdsConversionsHandler(store);
        Assert.Equal(new AdsConversionsView(true, Dataset, Now), await readSpace.HandleAsync(new GetSpaceAdsConversionsQuery(Space, Owner), CancellationToken.None));
        Assert.Equal(new AdsConversionsView(true, Dataset, Now), await readTeacher.HandleAsync(new GetTeacherAdsConversionsQuery(Owner), CancellationToken.None));

        await new DisconnectSpaceAdsConversionsHandler(store, Authority()).HandleAsync(new DisconnectSpaceAdsConversionsCommand(Space, Owner, Now), CancellationToken.None);
        await new DisconnectTeacherAdsConversionsHandler(store).HandleAsync(new DisconnectTeacherAdsConversionsCommand(Owner, Now), CancellationToken.None);

        Assert.Null(store.Spaces.Single().AccessTokenRef);
        Assert.Null(store.Teachers.Single().AccessTokenRef);
        Assert.Equal(AdsConversionsView.NotConnected, await readSpace.HandleAsync(new GetSpaceAdsConversionsQuery(Space, Owner), CancellationToken.None));
        Assert.Equal(AdsConversionsView.NotConnected, await readTeacher.HandleAsync(new GetTeacherAdsConversionsQuery(Owner), CancellationToken.None));
    }

    [Fact]
    public async Task DisconnectingWhatWasNeverConnected_DoesNothing()
    {
        var store = new Store();
        await new DisconnectTeacherAdsConversionsHandler(store).HandleAsync(new DisconnectTeacherAdsConversionsCommand(Owner, Now), CancellationToken.None);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public void TheCommands_DoNotPrintTheToken()
    {
        Assert.DoesNotContain("EAABnew", new ConnectSpaceAdsConversionsCommand(Space, Owner, Dataset, "EAABnew", Now).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("EAABnew", new ConnectTeacherAdsConversionsCommand(Owner, Dataset, "EAABnew", Now).ToString(), StringComparison.Ordinal);
    }
}
