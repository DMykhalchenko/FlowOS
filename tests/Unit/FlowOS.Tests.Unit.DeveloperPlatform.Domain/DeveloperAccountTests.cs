// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.DeveloperPlatform.Domain;

public sealed class DeveloperAccountTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Developer = new(Guid.NewGuid());
    private static readonly PlatformActorId Operator = new(Guid.NewGuid());

    private static DeveloperAccount Registered() => DeveloperAccount.Register(Developer, " Acme ", Now);

    [Fact]
    public void Register_TrimsTheName_AndRaisesRegistered()
    {
        var account = Registered();

        Assert.Equal("Acme", account.DisplayName);
        Assert.False(account.IsVerified);
        Assert.IsType<DeveloperAccountRegistered>(Assert.Single(account.DomainEvents));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Register_RefusesABlankName(string name) =>
        Assert.Equal(
            "developer_platform.display_name_invalid",
            Assert.Throws<InvalidOperationException>(() => DeveloperAccount.Register(Developer, name, Now)).Message);

    [Fact]
    public void Verify_Twice_RaisesOnce()
    {
        var account = Registered();

        account.Verify(Operator, "checked", Now);
        account.Verify(Operator, "checked", Now.AddDays(1));

        Assert.Equal(Now, account.VerifiedAt);
        Assert.Single(account.DomainEvents.OfType<DeveloperAccountVerified>());
    }

    [Fact]
    public void Verify_ASuspendedAccount_IsRefused()
    {
        var account = Registered();
        account.SuspendSelf(Now);

        Assert.Throws<InvalidOperationException>(() => account.Verify(Operator, "checked", Now));
    }

    [Fact]
    public void SelfSuspension_IsReversedByTheDeveloper_NotByAnOperator()
    {
        var account = Registered();
        account.SuspendSelf(Now);

        Assert.Throws<InvalidOperationException>(() => account.ReinstateByOperator(Operator, "fixed", Now));
        account.ReinstateSelf(Now);

        Assert.False(account.IsSuspended);
        Assert.Single(account.DomainEvents.OfType<DeveloperAccountReinstated>());
    }

    [Fact]
    public void AbuseSuspension_ReplacesASelfSuspension_AndOnlyAnOperatorReversesIt()
    {
        var account = Registered();
        account.SuspendSelf(Now);

        account.SuspendForAbuse(DeveloperSuspensionKind.Security, "leaked data", Operator, Now);

        Assert.Equal(DeveloperSuspensionKind.Security, account.SuspensionKind);
        Assert.Throws<InvalidOperationException>(() => account.ReinstateSelf(Now));
        account.ReinstateByOperator(Operator, "fixed", Now);
        Assert.False(account.IsSuspended);
    }

    [Fact]
    public void SelfSuspension_DoesNotReplaceAnAbuseSuspension()
    {
        var account = Registered();
        account.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "complaints upheld", Operator, Now);

        account.SuspendSelf(Now.AddDays(1));

        Assert.Equal(DeveloperSuspensionKind.Complaint, account.SuspensionKind);
        Assert.Single(account.DomainEvents.OfType<DeveloperAccountSuspended>());
    }

    [Fact]
    public void ASecurityFinding_ReplacesAComplaint_AndNotTheOtherWayRound()
    {
        var account = Registered();
        account.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "complaints upheld", Operator, Now);

        account.SuspendForAbuse(DeveloperSuspensionKind.Security, "leaked data", Operator, Now.AddDays(1));
        account.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "another complaint", Operator, Now.AddDays(2));

        Assert.Equal(DeveloperSuspensionKind.Security, account.SuspensionKind);
        Assert.Equal("leaked data", account.SuspensionReason);
        Assert.Equal(2, account.DomainEvents.OfType<DeveloperAccountSuspended>().Count());
    }

    [Fact]
    public void AbuseSuspension_NeedsAnAbuseKindAndAReason()
    {
        var account = Registered();

        Assert.Throws<InvalidOperationException>(
            () => account.SuspendForAbuse(DeveloperSuspensionKind.Self, "x", Operator, Now));
        Assert.Throws<InvalidOperationException>(
            () => account.SuspendForAbuse(DeveloperSuspensionKind.Security, " ", Operator, Now));
        Assert.False(account.IsSuspended);
    }

    [Fact]
    public void AnOperatorChange_NeedsAReason()
    {
        var account = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Studio tools", Now);

        var verify = Assert.Throws<InvalidOperationException>(() => account.Verify(Operator, " ", Now));
        account.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "complaints upheld", Operator, Now);
        var reinstate = Assert.Throws<InvalidOperationException>(() => account.ReinstateByOperator(Operator, new string('x', 501), Now));

        Assert.Equal("developer_platform.operator_reason_invalid", verify.Message);
        Assert.Equal("developer_platform.operator_reason_invalid", reinstate.Message);
        Assert.False(account.IsVerified);
        Assert.True(account.IsSuspended);
    }

    [Fact]
    public void ReinstateByOperator_CarriesWhoAndWhy()
    {
        var account = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Studio tools", Now);
        account.SuspendForAbuse(DeveloperSuspensionKind.Security, "leaked data", Operator, Now);
        account.ClearDomainEvents();

        account.ReinstateByOperator(Operator, "  key rotated ", Now);

        var raised = Assert.IsType<DeveloperAccountReinstated>(Assert.Single(account.DomainEvents));
        Assert.Equal((Operator, "key rotated"), (raised.OperatorId!.Value, raised.Reason));
    }
}
