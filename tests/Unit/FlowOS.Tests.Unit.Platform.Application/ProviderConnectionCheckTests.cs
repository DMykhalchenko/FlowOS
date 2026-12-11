// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Domain.Audit;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-321 (#7585 layer 4) — «Перевірити зʼєднання»: one light audit entry (who, which service), written before the call, and the probe of
// the asked service only.
public sealed class ProviderConnectionCheckTests
{
    [Fact]
    public async Task Check_AsksTheProbeOfTheTargetOnly_AndReturnsItsAnswer()
    {
        var sms = new FakeProbe(ConnectionCheckTarget.Sms, new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 812.5m));
        var monobank = new FakeProbe(ConnectionCheckTarget.Monobank, new ConnectionCheckResult(ConnectionCheckOutcome.Refused));
        var audit = new RecordingOperatorAuditRepository();
        var handler = new CheckProviderConnectionHandler([monobank, sms], audit.Trail());

        var result = await handler.HandleAsync(new CheckProviderConnectionCommand(TestOperator.Context, ConnectionCheckTarget.Sms), CancellationToken.None);

        Assert.Equal(new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 812.5m), result);
        Assert.Equal(1, sms.Calls);
        Assert.Equal(0, monobank.Calls);
    }

    [Fact]
    public async Task Check_WritesOneAuditEntryNamingTheService_BeforeTheCall()
    {
        var audit = new RecordingOperatorAuditRepository();
        var probe = new FakeProbe(ConnectionCheckTarget.Telegram, new ConnectionCheckResult(ConnectionCheckOutcome.Failing))
        {
            OnProbe = () => Assert.Equal(1, audit.SaveCount),
        };
        var handler = new CheckProviderConnectionHandler([probe], audit.Trail());

        await handler.HandleAsync(new CheckProviderConnectionCommand(TestOperator.Context, ConnectionCheckTarget.Telegram), CancellationToken.None);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.ProviderConnectionCheck, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.IntegrationProvider, entry.SubjectKind);
        Assert.Equal(ProviderConnectionSubjects.IdOf(ConnectionCheckTarget.Telegram), entry.SubjectId);
        Assert.Equal(1, probe.Calls);
    }

    [Fact]
    public async Task Check_OfAServiceWithNoProbe_IsNotConfigured_AndStillAudited()
    {
        var audit = new RecordingOperatorAuditRepository();
        var handler = new CheckProviderConnectionHandler([], audit.Trail());

        var result = await handler.HandleAsync(new CheckProviderConnectionCommand(TestOperator.Context, ConnectionCheckTarget.Monobank), CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.NotConfigured, result.Outcome);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public void SubjectIds_AreDistinctPerService_AndFromTheSignInProviderIds()
    {
        var ids = Enum.GetValues<ConnectionCheckTarget>().Select(ProviderConnectionSubjects.IdOf).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.DoesNotContain(new Guid("5a1f0001-0000-4000-8000-000000000003"), ids);
    }

    private sealed class FakeProbe(ConnectionCheckTarget target, ConnectionCheckResult answer) : IProviderConnectionProbe
    {
        public int Calls { get; private set; }

        public Action? OnProbe { get; init; }

        public ConnectionCheckTarget Target => target;

        public Task<ConnectionCheckResult> ProbeAsync(CancellationToken cancellationToken)
        {
            Calls++;
            OnProbe?.Invoke();
            return Task.FromResult(answer);
        }
    }
}
