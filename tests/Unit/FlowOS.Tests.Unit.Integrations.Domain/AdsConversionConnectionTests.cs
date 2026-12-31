// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class AdsConversionConnectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly MetaDatasetId Dataset = MetaDatasetId.Parse("123456789012345");

    private static AcceptedProcessingTerms Terms(int version = 1, DateTimeOffset? at = null) => AcceptedProcessingTerms.Accept(version, Owner, at ?? Now);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("12a4")]
    [InlineData("123/events")]
    [InlineData("١٢٣")]
    [InlineData("123456789012345678901234567890123")]
    public void DatasetId_RefusesAnythingButAsciiDigits(string? raw)
    {
        var error = Assert.Throws<InvalidOperationException>(() => MetaDatasetId.Parse(raw));

        Assert.Equal("ads_conversions.dataset_id_invalid", error.Message);
    }

    [Fact]
    public void DatasetId_IsTrimmed() => Assert.Equal("123", MetaDatasetId.Parse(" 123\n").Value);

    [Fact]
    public void Terms_NeedAVersionAndAPerson()
    {
        Assert.Throws<InvalidOperationException>(() => AcceptedProcessingTerms.Accept(0, Owner, Now));
        var error = Assert.Throws<InvalidOperationException>(() => AcceptedProcessingTerms.Accept(1, Guid.Empty, Now));

        Assert.Equal("ads_conversions.terms_not_accepted", error.Message);
    }

    [Fact]
    public void ANewConnection_IsNotConnected_AndBelongsToItsOwnerOnly()
    {
        AdsConversionConnection space = SpaceAdsConversionConnection.For(TenantId.New());
        AdsConversionConnection teacher = TeacherAdsConversionConnection.For(PlatformActorId.New());

        Assert.False(space.IsConnected);
        Assert.False(teacher.IsConnected);
        Assert.IsAssignableFrom<ITenantOwned>(space);
        Assert.IsAssignableFrom<IPlatformOwned>(teacher);
        Assert.IsNotAssignableFrom<ITenantOwned>(teacher);
    }

    [Fact]
    public void Connect_KeepsWhoAcceptedWhichTermsAndWhen_AndTheEventCarriesNoToken()
    {
        var tenant = TenantId.New();
        var connection = SpaceAdsConversionConnection.For(tenant);

        connection.Connect(Dataset, "cipher-text", Terms(3), Now);

        Assert.True(connection.IsConnected);
        Assert.Equal((3, Now, Owner), (connection.TermsVersion, connection.TermsAcceptedAt, connection.TermsAcceptedByUserId));
        var raised = Assert.IsType<SpaceAdsConversionsConnected>(Assert.Single(connection.DomainEvents));
        Assert.Equal(new SpaceAdsConversionsConnected(tenant, Dataset.Value, 3, Owner, Now), raised);
        Assert.DoesNotContain("cipher-text", raised.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Connect_Again_ReplacesTheTokenAndTheTerms_AndKeepsTheFirstDate()
    {
        var connection = TeacherAdsConversionConnection.For(PlatformActorId.New());
        connection.Connect(Dataset, "first", Terms(), Now);

        var later = Now.AddDays(2);
        connection.Connect(MetaDatasetId.Parse("999"), "second", Terms(2, later), later);

        Assert.Equal(("999", "second", 2, later), (connection.DatasetId, connection.AccessTokenRef, connection.TermsVersion, connection.TermsAcceptedAt));
        Assert.Equal((Now, later), (connection.CreatedAt, connection.UpdatedAt));
    }

    [Fact]
    public void Connect_WithoutATokenOrADataset_IsRefusedAndChangesNothing()
    {
        var connection = SpaceAdsConversionConnection.For(TenantId.New());

        Assert.Equal("ads_conversions.token_required", Assert.Throws<InvalidOperationException>(() => connection.Connect(Dataset, " ", Terms(), Now)).Message);
        Assert.Equal("ads_conversions.dataset_id_invalid", Assert.Throws<InvalidOperationException>(() => connection.Connect(default, "t", Terms(), Now)).Message);
        Assert.False(connection.IsConnected);
        Assert.Empty(connection.DomainEvents);
    }

    [Fact]
    public void Disconnect_DeletesTheTokenAndTheDataset_KeepsTheAcceptedTerms_AndIsIdempotent()
    {
        var actor = PlatformActorId.New();
        var connection = TeacherAdsConversionConnection.For(actor);
        connection.Connect(Dataset, "cipher-text", Terms(), Now);
        connection.ClearDomainEvents();

        var later = Now.AddHours(1);
        connection.Disconnect(later);
        connection.Disconnect(later.AddHours(1));

        Assert.False(connection.IsConnected);
        Assert.Null(connection.AccessTokenRef);
        Assert.Null(connection.DatasetId);
        Assert.Equal((1, later), (connection.TermsVersion, connection.UpdatedAt));
        Assert.Equal(new TeacherAdsConversionsDisconnected(actor, later), Assert.Single(connection.DomainEvents));
    }
}
