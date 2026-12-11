// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-321 (#7585) — the flag «verified» of a sign-in provider: a reason, one audit entry committed with the flag, a
// refusal that leaves nothing behind.
public sealed class SignInProviderVerificationHandlerTests
{
    private const string Reason = "Meta approved the app review, see #4520";

    private static (SignInProviderVerificationHandler Handler, FakeSignInProviderVerificationStore Store, RecordingOperatorAuditRepository Audit) Build()
    {
        var store = new FakeSignInProviderVerificationStore();
        var audit = new RecordingOperatorAuditRepository();
        return (new SignInProviderVerificationHandler(store, audit.Trail(), TimeProvider.System), store, audit);
    }

    [Fact]
    public async Task MarkVerified_CreatesTheRow_AndWritesOneAuditEntryCommittedWithIt()
    {
        var (handler, store, audit) = Build();

        await handler.MarkVerifiedAsync(
            new MarkSignInProviderVerifiedCommand(TestOperator.Context, SignInProviderKind.Facebook, Reason), CancellationToken.None);

        var row = Assert.Single(store.Rows);
        Assert.True(row.IsVerified);
        Assert.Equal(Reason, row.Reason);
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.SignInProviderVerify, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.SignInProvider, entry.SubjectKind);
        Assert.Equal(SignInProviderSubjects.IdOf(SignInProviderKind.Facebook), entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal(0, audit.SaveCount);
        var change = Assert.Single(entry.Changes);
        Assert.Equal((OperatorAuditFields.SignInProviderVerified, "false", "true"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task Withdraw_TakesTheFlagBack_AndWritesItsOwnAuditEntry()
    {
        var (handler, store, audit) = Build();
        await handler.MarkVerifiedAsync(
            new MarkSignInProviderVerifiedCommand(TestOperator.Context, SignInProviderKind.Facebook, Reason), CancellationToken.None);

        await handler.WithdrawAsync(
            new WithdrawSignInProviderVerificationCommand(TestOperator.Context, SignInProviderKind.Facebook, "Meta switched the app back to development"),
            CancellationToken.None);

        Assert.False(Assert.Single(store.Rows).IsVerified);
        Assert.Equal(
            [OperatorAuditActions.SignInProviderVerify, OperatorAuditActions.SignInProviderWithdraw],
            audit.Entries.Select(e => e.Action));
        var change = Assert.Single(audit.Entries[1].Changes);
        Assert.Equal(("true", "false"), (change.Before, change.After));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task MarkVerified_WithoutARealReason_IsRefused_AndChangesNothing(string? reason)
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.MarkVerifiedAsync(
            new MarkSignInProviderVerifiedCommand(TestOperator.Context, SignInProviderKind.Google, reason!), CancellationToken.None));

        Assert.Equal(SignInProviderErrors.ReasonRequired, ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task MarkVerified_OfAVerifiedProvider_IsRefused_AndWritesNoSecondEntry()
    {
        var (handler, _, audit) = Build();
        var command = new MarkSignInProviderVerifiedCommand(TestOperator.Context, SignInProviderKind.Google, Reason);
        await handler.MarkVerifiedAsync(command, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.MarkVerifiedAsync(command, CancellationToken.None));

        Assert.Equal(SignInProviderErrors.AlreadyVerified, ex.Message);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Withdraw_OfAProviderVerifiedByDefault_WritesItsFirstRowWithdrawn_AndAudits()
    {
        var (handler, store, audit) = Build();

        await handler.WithdrawAsync(
            new WithdrawSignInProviderVerificationCommand(TestOperator.Context, SignInProviderKind.Telegram, Reason), CancellationToken.None);

        var row = Assert.Single(store.Rows);
        Assert.Equal((SignInProviderKind.Telegram, false, Reason), (row.Provider, row.IsVerified, row.Reason));
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.SignInProviderWithdraw, entry.Action);
        var change = Assert.Single(entry.Changes);
        Assert.Equal(("true", "false"), (change.Before, change.After));
    }

    [Fact]
    public async Task Withdraw_OfAProviderNeverVerified_IsRefused()
    {
        var (handler, store, audit) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.WithdrawAsync(
            new WithdrawSignInProviderVerificationCommand(TestOperator.Context, SignInProviderKind.Facebook, Reason), CancellationToken.None));

        Assert.Equal(SignInProviderErrors.NotVerified, ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public void EveryProviderHasItsOwnAuditSubject()
    {
        var ids = Enum.GetValues<SignInProviderKind>().Select(SignInProviderSubjects.IdOf).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }
}
