namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

public sealed class StandStatesTests
{
    // The answer of `flowos stand seed state host-first-day` on the staging stand, as measured on 2026-11-22.
    private const string Answer = """
        staging/host-first-day
          generation  — (no reset of this state was made through this tool; the names below are those of the catalogue)
          held by     nobody
          spaces      demo-s7
          accounts    s7.host@demo.flowos.ua
          sign in     a session per account, no password: scripts/tooling/stand-session.ps1 -BaseUrl <stand> -Email <account>  (FlowOS repo), then --cookie= for cdpshot.js
        """;

    // `flowos stand seed state student-debt` on staging, 2026-11-22: two accounts, the second on a continuation line.
    private const string TwoSides = """
        staging/student-debt
          held by     nobody
          spaces      demo-debt
          accounts    debt.host@demo.flowos.ua
                      debt.student@demo.flowos.ua
          sign in     a session per account, no password: scripts/tooling/stand-session.ps1 -BaseUrl <stand> -Email <account>
        """;

    [Fact]
    public void Accounts_ReadsTheContinuationLinesToo()
    {
        Assert.Equal(["debt.host@demo.flowos.ua", "debt.student@demo.flowos.ua"], StandStates.Accounts(TwoSides));
    }

    [Fact]
    public void AccountFor_AStudentWalkTakesTheStudentNotTheFirst()
    {
        Assert.Equal("debt.student@demo.flowos.ua", StandStates.AccountFor(TwoSides, student: true));
        Assert.Equal("debt.host@demo.flowos.ua", StandStates.AccountFor(TwoSides, student: false));
    }

    [Fact]
    public void AccountFor_FallsBackToTheFirstWhenNoNameMatches()
    {
        Assert.Equal("s7.host@demo.flowos.ua", StandStates.AccountFor(Answer, student: true));
    }

    [Fact]
    public void Accounts_IsEmptyWhenTheCatalogueWasNotReached()
    {
        Assert.Empty(StandStates.Accounts("staging/host-first-day\n  catalogue   unavailable — the stand's door was not reached from this host, so the slugs and accounts are unknown"));
    }

    [Fact]
    public void Accounts_DoesNotReadAnEmailFromTheSignInHint()
    {
        Assert.Empty(StandStates.Accounts("  sign in     scripts/tooling/stand-session.ps1 -Email someone@demo.flowos.ua"));
    }

    [Fact]
    public void Accounts_DoesNotReadALineThatOnlyStartsWithTheWord()
    {
        Assert.Equal(["a@demo.flowos.ua"], StandStates.Accounts("  accounts    a@demo.flowos.ua\n  accounts-archived    old@demo.flowos.ua"));
    }

    [Fact]
    public void GenerationOf_ReadsTheGenerationLineOfAStateAnswer()
    {
        Assert.Equal("20261127233457", StandStates.GenerationOf("staging/host-first-day\n  generation  20261127233457\n  held by     nobody\n"));
        Assert.Equal("—", StandStates.GenerationOf(Answer));
        Assert.Null(StandStates.GenerationOf("staging/host-first-day\n  held by     nobody\n"));
    }
}
