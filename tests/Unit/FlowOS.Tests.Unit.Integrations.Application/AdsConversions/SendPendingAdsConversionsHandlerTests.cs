// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.AdsConversions;

// #13976 layer 4 — what is recorded, what is sent, to whose dataset, and what is left behind (DEC-456, rules 1, 3, 5 and 6).
public sealed class SendPendingAdsConversionsHandlerTests
{
    private const string SpaceDataset = "1234567890123456";
    private const string TeacherDataset = "6543210987654321";
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly AdsRecipient ToSpace = new AdsRecipient.Space(Space);
    private static readonly AdsRecipient ToTeacher = new AdsRecipient.Teacher(Teacher);
    private static readonly Guid Visitor = Guid.NewGuid();
    private static readonly AdsConversionFact Booked = new AdsConversionFact.Happened(Now.AddMinutes(-2), "https://flowos.example/s/studio", null);

    private readonly Permissions _permissions = new();
    private readonly Pending _pending = new();
    private readonly IAdsConversionConnectionRepository _connections = Substitute.For<IAdsConversionConnectionRepository>();
    private readonly IAdsConversionFacts _facts = Substitute.For<IAdsConversionFacts>();
    private readonly IMetaConversionsApi _api = Substitute.For<IMetaConversionsApi>();
    private readonly ICredentialEncryptionService _spaceTokens = Substitute.For<ICredentialEncryptionService>();
    private readonly IPersonCredentialEncryptionService _teacherTokens = Substitute.For<IPersonCredentialEncryptionService>();
    private readonly List<(string Dataset, string Token, MetaConversionEvent Event)> _sent = [];
    private MetaSendOutcome _answer = MetaSendOutcome.Accepted;

    public SendPendingAdsConversionsHandlerTests()
    {
        var space = SpaceAdsConversionConnection.For(Space);
        space.Connect(MetaDatasetId.Parse(SpaceDataset), "space-cipher", AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now), Now);
        var teacher = TeacherAdsConversionConnection.For(Teacher);
        teacher.Connect(MetaDatasetId.Parse(TeacherDataset), "teacher-cipher", AcceptedProcessingTerms.Accept(1, Teacher.Value, Now), Now);
        _connections.ReadAsync(ToSpace, Arg.Any<CancellationToken>()).Returns(space);
        _connections.ReadAsync(ToTeacher, Arg.Any<CancellationToken>()).Returns(teacher);
        _spaceTokens.Decrypt("space-cipher", Space).Returns("space-token");
        _teacherTokens.Decrypt("teacher-cipher", Teacher).Returns("teacher-token");
        _facts.ReadAsync(Arg.Any<AdsRecipient>(), Arg.Any<AdsConversionKind>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Booked);
        _api.SendEventAsync(Arg.Any<MetaDatasetId>(), Arg.Any<string>(), Arg.Any<MetaConversionEvent>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _sent.Add((call.Arg<MetaDatasetId>().Value, call.Arg<string>(), call.Arg<MetaConversionEvent>()));
            return _answer;
        });
    }

    private Task<AdsConversionsPass> PassAsync() => new SendPendingAdsConversionsHandler(
        _pending, _permissions, _connections, _facts, _api, _spaceTokens, _teacherTokens, new Clock(), NullLogger<SendPendingAdsConversionsHandler>.Instance).HandleAsync(CancellationToken.None);

    private Task RecordAsync(AdsRecipient recipient, Guid subject, AdsConversionKind kind = AdsConversionKind.Booking, Guid? visitor = null) =>
        new RecordAdsConversionHandler(_permissions, _pending, new Clock()).HandleAsync(new RecordAdsConversionCommand(recipient, visitor ?? Visitor, kind, subject), CancellationToken.None);

    private void Allow(AdsRecipient recipient, Guid? visitor = null, DateTimeOffset? at = null) => _permissions.Give(recipient, visitor ?? Visitor, at ?? Now.AddHours(-1));

    [Fact]
    public async Task WithoutAPermissionToThisRecipient_NothingIsRecorded()
    {
        await RecordAsync(ToSpace, Guid.NewGuid());
        Allow(ToTeacher);
        await RecordAsync(ToSpace, Guid.NewGuid());
        Allow(ToSpace, at: Now.AddDays(-7));
        await RecordAsync(ToSpace, Guid.NewGuid());

        Assert.Empty(_pending.Rows);
    }

    [Fact]
    public async Task ABooking_GoesToItsOwnersDataset_AndBothRowsAreErased()
    {
        Allow(ToSpace);
        Allow(ToTeacher);
        await RecordAsync(ToTeacher, Guid.NewGuid());
        var eventId = Assert.Single(_pending.Rows).Id;

        Assert.Equal(new AdsConversionsPass(1, 0, 0), await PassAsync());

        var (dataset, token, told) = Assert.Single(_sent);
        Assert.Equal((TeacherDataset, "teacher-token"), (dataset, token));
        Assert.Equal(("Schedule", eventId, Now.AddMinutes(-2), "https://flowos.example/s/studio", "Mozilla/5.0"), (told.Name, told.Id, told.At, told.PageAddress, told.UserAgent));
        Assert.Equal(_permissions.MarkOf(ToSpace, Visitor), told.ClickMark);
        Assert.Null(told.Value);
        Assert.Empty(_pending.Rows);
        Assert.False(_permissions.Has(ToTeacher, Visitor));
        Assert.True(_permissions.Has(ToSpace, Visitor));
    }

    [Theory]
    [InlineData(MetaSendOutcome.Accepted, 1)]
    [InlineData(MetaSendOutcome.Refused, 0)]
    [InlineData(MetaSendOutcome.Unreachable, 0)]
    public async Task TheOwnerSeesTheMomentOfAnEvent_OnlyWhenMetaTookIt(MetaSendOutcome answer, int times)
    {
        _answer = answer;
        Allow(ToTeacher);
        await RecordAsync(ToTeacher, Guid.NewGuid());

        await PassAsync();

        await _connections.Received(times).RecordEventAsync(ToTeacher, TeacherDataset, Now.AddMinutes(-2), Arg.Any<CancellationToken>());
        await _connections.DidNotReceive().RecordEventAsync(ToSpace, Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFailureToSaveThatMoment_LeavesTheEventCountedAsSent_AndItIsNotSentAgain()
    {
        _connections.RecordEventAsync(Arg.Any<AdsRecipient>(), Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("down"));
        Allow(ToTeacher);
        await RecordAsync(ToTeacher, Guid.NewGuid());

        Assert.Equal(new AdsConversionsPass(1, 0, 0), await PassAsync());
        Assert.Equal(new AdsConversionsPass(0, 0, 0), await PassAsync());
        Assert.Single(_sent);
    }

    [Fact]
    public async Task APurchase_WaitsForTheMoney_ThenCarriesTheSum_Once()
    {
        Allow(ToSpace);
        var purchase = Guid.NewGuid();
        await RecordAsync(ToSpace, purchase, AdsConversionKind.MembershipPurchase);
        _facts.ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, purchase, Arg.Any<CancellationToken>())
            .Returns(new AdsConversionFact.Waiting(), new AdsConversionFact.Happened(Now, "https://flowos.example/s/studio", 125_050));

        await PassAsync();
        Assert.Empty(_sent);
        Assert.Single(_pending.Rows);

        await PassAsync();
        await PassAsync();

        var told = Assert.Single(_sent).Event;
        Assert.Equal(("Purchase", 1250.50m), (told.Name, told.Value));
        Assert.Empty(_pending.Rows);
    }

    [Fact]
    public async Task TheClickMark_StaysWhileAnotherEventOfTheSameVisitorWaits()
    {
        Allow(ToSpace);
        var (booking, purchase) = (Guid.NewGuid(), Guid.NewGuid());
        await RecordAsync(ToSpace, booking);
        await RecordAsync(ToSpace, purchase, AdsConversionKind.MembershipPurchase);
        _facts.ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, purchase, Arg.Any<CancellationToken>()).Returns(new AdsConversionFact.Waiting());

        await PassAsync();

        Assert.Single(_sent);
        Assert.True(_permissions.Has(ToSpace, Visitor));
        Assert.Equal(purchase, Assert.Single(_pending.Rows).SubjectId);
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("expired")]
    [InlineData("cancelled")]
    [InlineData("disconnected")]
    public async Task WhatWasTakenBackSinceTheBooking_IsNotSent_AndDoesNotStay(string since)
    {
        Allow(ToSpace);
        await RecordAsync(ToSpace, Guid.NewGuid());
        switch (since)
        {
            case "refused":
                _permissions.TakeBack(ToSpace, Visitor);
                break;
            case "expired":
                _permissions.Give(ToSpace, Visitor, Now.AddDays(-7));
                break;
            case "cancelled":
                _facts.ReadAsync(ToSpace, Arg.Any<AdsConversionKind>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdsConversionFact.WillNotHappen());
                break;
            case "disconnected":
                (await _connections.ReadAsync(ToSpace, CancellationToken.None))!.Disconnect(Now);
                break;
        }

        await PassAsync();

        Assert.Empty(_sent);
        Assert.Empty(_pending.Rows);
    }

    [Fact]
    public async Task ARefusedEvent_IsNotKeptForLater()
    {
        _answer = MetaSendOutcome.Refused;
        Allow(ToSpace);
        await RecordAsync(ToSpace, Guid.NewGuid());

        Assert.Equal(new AdsConversionsPass(0, 1, 0), await PassAsync());

        Assert.Empty(_pending.Rows);
        Assert.False(_permissions.Has(ToSpace, Visitor));
    }

    [Fact]
    public async Task WhileMetaDoesNotAnswer_TheEventWaits_AndGoesLaterUnderTheSameId()
    {
        _answer = MetaSendOutcome.Unreachable;
        Allow(ToSpace);
        await RecordAsync(ToSpace, Guid.NewGuid());
        await PassAsync();
        Assert.Single(_pending.Rows);
        Assert.True(_permissions.Has(ToSpace, Visitor));

        _answer = MetaSendOutcome.Accepted;
        await PassAsync();

        Assert.Equal(2, _sent.Count);
        Assert.Equal(_sent[0].Event.Id, _sent[1].Event.Id);
        Assert.Empty(_pending.Rows);
    }

    [Fact]
    public async Task ADatasetThatDoesNotAnswer_IsAskedOncePerPass_AndTheOthersAreServed()
    {
        var second = Guid.NewGuid();
        Allow(ToSpace);
        Allow(ToSpace, second);
        Allow(ToTeacher);
        await RecordAsync(ToSpace, Guid.NewGuid());
        await RecordAsync(ToSpace, Guid.NewGuid(), visitor: second);
        await RecordAsync(ToTeacher, Guid.NewGuid());
        _api.SendEventAsync(MetaDatasetId.Parse(SpaceDataset), Arg.Any<string>(), Arg.Any<MetaConversionEvent>(), Arg.Any<CancellationToken>()).Returns(MetaSendOutcome.Unreachable);

        Assert.Equal(new AdsConversionsPass(1, 0, 1), await PassAsync());

        await _api.Received(1).SendEventAsync(MetaDatasetId.Parse(SpaceDataset), Arg.Any<string>(), Arg.Any<MetaConversionEvent>(), Arg.Any<CancellationToken>());
        Assert.Equal(2, _pending.Rows.Count);
    }

    [Fact]
    public async Task ARowThatCannotBeRead_HoldsBackNobodyElse()
    {
        Allow(ToSpace);
        Allow(ToTeacher);
        await RecordAsync(ToSpace, Guid.NewGuid());
        await RecordAsync(ToTeacher, Guid.NewGuid());
        _facts.ReadAsync(ToSpace, Arg.Any<AdsConversionKind>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db"));

        await PassAsync();

        Assert.Equal(TeacherDataset, Assert.Single(_sent).Dataset);
        Assert.Single(_pending.Rows);
    }

    [Fact]
    public async Task ATokenNobodyCanDecrypt_IsNotTriedForSevenDays()
    {
        _spaceTokens.Decrypt("space-cipher", Space).Throws(new CryptographicException());
        Allow(ToSpace);
        await RecordAsync(ToSpace, Guid.NewGuid());

        Assert.Equal(new AdsConversionsPass(0, 1, 0), await PassAsync());

        Assert.Empty(_sent);
        Assert.Empty(_pending.Rows);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Pending : IPendingAdsConversionRepository
    {
        public List<PendingAdsConversion> Rows { get; } = [];

        private static AdsRecipient Of(PendingAdsConversion row) => row is SpacePendingAdsConversion space ? new AdsRecipient.Space(space.TenantId) : new AdsRecipient.Teacher(((TeacherPendingAdsConversion)row).ActorId);

        public Task RecordAsync(PendingAdsConversion conversion, CancellationToken cancellationToken)
        {
            Rows.Add(conversion);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PendingAdsConversion>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PendingAdsConversion>>([.. Rows]);
        public Task<bool> AnyForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => Task.FromResult(Rows.Exists(r => Of(r) == recipient && r.VisitorKey == visitorKey));

        public Task DeleteAsync(PendingAdsConversion conversion, CancellationToken cancellationToken)
        {
            Rows.RemoveAll(r => r.Id == conversion.Id);
            return Task.CompletedTask;
        }

        public Task DeleteForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> DeleteRecordedBeforeAsync(DateTimeOffset moment, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Permissions : IAdClickPermissionRepository
    {
        private readonly Dictionary<(AdsRecipient, Guid), AdClickPermission> _rows = [];

        public void Give(AdsRecipient recipient, Guid visitor, DateTimeOffset at)
        {
            AdClickPermission permission = recipient is AdsRecipient.Space space ? SpaceAdClickPermission.Of(space.TenantId, visitor) : TeacherAdClickPermission.Of(((AdsRecipient.Teacher)recipient).ActorId, visitor);
            permission.Give(MetaClickMark.FromClick("click", at), "Mozilla/5.0", at);
            _rows[(recipient, visitor)] = permission;
        }

        public void TakeBack(AdsRecipient recipient, Guid visitor) => _rows.Remove((recipient, visitor));
        public bool Has(AdsRecipient recipient, Guid visitor) => _rows.ContainsKey((recipient, visitor));
        public string MarkOf(AdsRecipient recipient, Guid visitor) => _rows[(recipient, visitor)].ClickMark;

        public Task<AdClickPermission?> FindAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => Task.FromResult(_rows.GetValueOrDefault((recipient, visitorKey)));

        public Task DeleteUsedAsync(AdClickPermission permission, CancellationToken cancellationToken)
        {
            foreach (var key in _rows.Where(r => r.Value == permission).Select(r => r.Key).ToList())
                _rows.Remove(key);
            return Task.CompletedTask;
        }

        public void Add(AdClickPermission permission) => throw new NotSupportedException();
        public void Remove(AdClickPermission permission) => throw new NotSupportedException();
        public Task<IReadOnlyList<AdClickPermission>> ListCurrentAsync(Guid visitorKey, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
