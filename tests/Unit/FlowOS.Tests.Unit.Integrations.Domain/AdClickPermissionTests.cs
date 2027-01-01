// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

// #13976 — a visitor's permission: what is kept, for how long, and only for an owner whose connection is on.
public sealed class AdClickPermissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Visitor = Guid.NewGuid();
    private static readonly TenantId Space = TenantId.New();

    private readonly FakeConnections _connections = new();
    private readonly FakePermissions _permissions = new();
    private readonly FakePending _pending = new();

    private Task AllowAsync(AdsRecipient recipient, string clickId = "IwAR0abc_-.1", string? userAgent = "Mozilla/5.0") =>
        new AllowAdClickHandler(_connections, _permissions, new FixedClock(Now))
            .HandleAsync(new AllowAdClickCommand(recipient, Visitor, clickId, userAgent), CancellationToken.None);

    private void ConnectSpace()
    {
        var connection = SpaceAdsConversionConnection.For(Space);
        connection.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now), Now);
        _connections.OfSpace = connection;
    }

    [Fact]
    public void TheClickMark_IsMetasFbcForm() =>
        Assert.Equal($"fb.1.{Now.ToUnixTimeMilliseconds()}.IwAR0abc", MetaClickMark.FromClick("IwAR0abc", Now).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("<script>")]
    [InlineData("клік")]
    public void AnAddressThatCarriesNoClickId_IsRefused(string? clickId)
    {
        Assert.False(MetaClickMark.IsClickId(clickId));
        Assert.Equal("ads_conversions.click_id_invalid", Assert.Throws<InvalidOperationException>(() => MetaClickMark.FromClick(clickId, Now)).Message);
    }

    [Fact]
    public void AClickIdIsBounded()
    {
        Assert.True(MetaClickMark.IsClickId(new string('a', MetaClickMark.MaxClickIdLength)));
        Assert.False(MetaClickMark.IsClickId(new string('a', MetaClickMark.MaxClickIdLength + 1)));
        Assert.True(MetaClickMark.FromClick(new string('a', MetaClickMark.MaxClickIdLength), Now).Value.Length <= MetaClickMark.MaxLength);
    }

    [Fact]
    public void ThePermission_LastsSevenDays_AndALongUserAgentIsCut()
    {
        var permission = SpaceAdClickPermission.Of(Space, Visitor);

        permission.Give(MetaClickMark.FromClick("x", Now), new string('u', 600), Now);

        Assert.Equal(AdClickPermission.UserAgentMaxLength, permission.UserAgent!.Length);
        Assert.True(permission.IsCurrent(Now.AddDays(7).AddSeconds(-1)));
        Assert.False(permission.IsCurrent(Now.AddDays(7)));
    }

    [Fact]
    public async Task AllowingASpaceThatIsConnected_StoresItsOwnRow()
    {
        ConnectSpace();

        await AllowAsync(new AdsRecipient.Space(Space));

        var stored = Assert.IsType<SpaceAdClickPermission>(Assert.Single(_permissions.Added));
        Assert.Equal((Space, Visitor, Now.AddDays(7), "Mozilla/5.0"), (stored.TenantId, stored.VisitorKey, stored.ExpiresAt, stored.UserAgent));
        Assert.Equal(1, _permissions.Saves);
    }

    [Fact]
    public async Task AllowingAgain_ReplacesTheMark_InsteadOfASecondRow()
    {
        ConnectSpace();
        var earlier = SpaceAdClickPermission.Of(Space, Visitor);
        earlier.Give(MetaClickMark.FromClick("first", Now.AddDays(-3)), null, Now.AddDays(-3));
        _permissions.Stored = earlier;

        await AllowAsync(new AdsRecipient.Space(Space), "second");

        Assert.EndsWith(".second", earlier.ClickMark, StringComparison.Ordinal);
        Assert.Equal(Now.AddDays(7), earlier.ExpiresAt);
        Assert.Empty(_permissions.Added);
        Assert.Equal(1, _permissions.Saves);
    }

    [Fact]
    public async Task AnOwnerWithoutAConnection_GetsNothingStored()
    {
        ConnectSpace();

        // The space is connected; the teacher of a rented hall is not, and the hall's connection is no permission for theirs.
        await AllowAsync(new AdsRecipient.Teacher(PlatformActorId.New()));

        Assert.Empty(_permissions.Added);
        Assert.Equal(0, _permissions.Saves);
    }

    [Fact]
    public async Task SwitchedOff_WhatThisBrowserLeftIsDeleted_TheWaitingEventsEvenWithoutAMark()
    {
        var recipient = new AdsRecipient.Space(TenantId.New());
        var visitor = Guid.NewGuid();
        var refuse = new RefuseAdClickHandler(_permissions, _pending);

        await refuse.HandleAsync(new RefuseAdClickCommand(recipient, visitor), CancellationToken.None);
        Assert.Empty(_permissions.Removed);
        Assert.Equal(0, _permissions.Saves);
        Assert.Equal((recipient, visitor), Assert.Single(_pending.Deleted));

        _permissions.Stored = SpaceAdClickPermission.Of(recipient.TenantId, visitor);
        await refuse.HandleAsync(new RefuseAdClickCommand(recipient, visitor), CancellationToken.None);

        Assert.Same(_permissions.Stored, Assert.Single(_permissions.Removed));
        Assert.Equal(1, _permissions.Saves);
    }

    private sealed class FakePending : IPendingAdsConversionRepository
    {
        public List<(AdsRecipient Recipient, Guid Visitor)> Deleted { get; } = [];

        public Task DeleteForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken)
        {
            Deleted.Add((recipient, visitorKey));
            return Task.CompletedTask;
        }

        public Task RecordAsync(PendingAdsConversion conversion, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PendingAdsConversion>> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> AnyForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(PendingAdsConversion conversion, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> DeleteRecordedBeforeAsync(DateTimeOffset moment, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    // Only what the handler reads: the connection of one space.
    private sealed class FakeConnections : IAdsConversionConnectionRepository
    {
        public SpaceAdsConversionConnection? OfSpace { get; set; }

        public Task<SpaceAdsConversionConnection?> FindForSpaceAsync(TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult(OfSpace?.TenantId == tenantId ? OfSpace : null);

        public Task<TeacherAdsConversionConnection?> FindForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<TeacherAdsConversionConnection?>(null);

        public Task<AdsConversionConnection?> ReadAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RecordEventAsync(AdsRecipient recipient, string datasetId, DateTimeOffset at, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveForTeacherAsync(PlatformActorId actorId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public void Add(AdsConversionConnection connection) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakePermissions : IAdClickPermissionRepository
    {
        public Task DeleteUsedAsync(AdClickPermission permission, CancellationToken cancellationToken) => throw new NotSupportedException();
        public AdClickPermission? Stored { get; set; }
        public List<AdClickPermission> Added { get; } = [];
        public int Saves { get; private set; }

        public Task<AdClickPermission?> FindAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => Task.FromResult(Stored);
        public void Add(AdClickPermission permission) => Added.Add(permission);
        public List<AdClickPermission> Removed { get; } = [];
        public void Remove(AdClickPermission permission) => Removed.Add(permission);
        public Task<IReadOnlyList<AdClickPermission>> ListCurrentAsync(Guid visitorKey, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
