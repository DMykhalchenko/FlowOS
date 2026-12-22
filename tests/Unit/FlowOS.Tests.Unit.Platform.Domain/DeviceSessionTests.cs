using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// ADR-0032 — a person's native-shell session: hashed opaque tokens, rotation with reuse detection, and the security stamp as the one revoker.
public sealed class DeviceSessionTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static (DeviceSession Session, FirstPartyTokenPair Tokens) Granted(string stamp = "stamp-1")
        => DeviceSession.Grant(PlatformActorId.New(), "flowos-shell-android", "device-id-1", "Pixel of Olena", stamp, At);

    [Fact]
    public void Grant_StoresOnlyHashes_AndTheDeviceIdIsNeverKept()
    {
        var (session, tokens) = Granted();

        Assert.Equal(FirstPartySecret.HashOf(tokens.AccessValue), tokens.Access.Hash);
        Assert.Equal(FirstPartySecret.HashOf(tokens.RefreshValue), tokens.Refresh.Hash);
        Assert.NotEqual(tokens.AccessValue, tokens.Access.Hash);
        Assert.StartsWith(FirstPartySecret.AccessPrefix, tokens.AccessValue);
        Assert.StartsWith(FirstPartySecret.RefreshPrefix, tokens.RefreshValue);
        Assert.Equal(FirstPartySecret.HashOf("device-id-1"), session.DeviceHash);
        Assert.NotEqual("device-id-1", session.DeviceHash);
        Assert.Equal(session.Id, tokens.Access.SessionId);
        Assert.Equal(session.ActorId, tokens.Refresh.ActorId);
    }

    [Fact]
    public void Grant_GivesAnHourToTheAccessToken_AndThirtyDaysToTheRefreshToken()
    {
        var (_, tokens) = Granted();

        Assert.Equal(At.AddHours(1), tokens.Access.ExpiresAt);
        Assert.Equal(At.AddDays(30), tokens.Refresh.ExpiresAt);
    }

    [Fact]
    public void Tokens_NeverPrintTheirValues()
    {
        var (_, tokens) = Granted();

        Assert.DoesNotContain(tokens.AccessValue, tokens.ToString());
        Assert.DoesNotContain(tokens.RefreshValue, tokens.ToString());
    }

    [Fact]
    public void Grant_WithoutAStampOrADevice_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => DeviceSession.Grant(PlatformActorId.New(), "c", "d", "l", " ", At));
        Assert.Throws<ArgumentException>(() => DeviceSession.Grant(PlatformActorId.New(), "c", " ", "l", "s", At));
        Assert.Throws<ArgumentException>(() => DeviceSession.Grant(PlatformActorId.New(), " ", "d", "l", "s", At));
    }

    [Fact]
    public void Refresh_SpendsTheOldTokenAndIssuesANewPair()
    {
        var (session, first) = Granted();
        var later = At.AddMinutes(30);

        var (check, second) = session.Refresh(first.Refresh, "stamp-1", later);

        Assert.Equal(FirstPartyTokenCheck.Valid, check);
        Assert.NotNull(second);
        Assert.Equal(later, first.Refresh.RotatedAt);
        Assert.NotEqual(first.RefreshValue, second.RefreshValue);
        Assert.Equal(later.AddDays(30), second.Refresh.ExpiresAt);
        Assert.Equal(later, session.LastUsedAt);
        Assert.False(session.IsRevoked);
    }

    [Fact]
    public void Refresh_WithASpentToken_EndsTheWholeSession_AndSaysWhy()
    {
        var (session, first) = Granted();
        session.Refresh(first.Refresh, "stamp-1", At.AddMinutes(1));

        var (check, tokens) = session.Refresh(first.Refresh, "stamp-1", At.AddMinutes(2));

        Assert.Equal(FirstPartyTokenCheck.Reused, check);
        Assert.Null(tokens);
        Assert.True(session.IsRevoked);
        Assert.Equal(DeviceSessionRevokeReason.RefreshReused, session.RevokeReason);
        var raised = Assert.IsType<DeviceSessionRevoked>(Assert.Single(session.DomainEvents));
        Assert.Equal(DeviceSessionRevokeReason.RefreshReused, raised.Reason);
        Assert.Equal(session.Id, raised.SessionId);
    }

    [Fact]
    public void Refresh_AfterTheThirtyDays_IsExpired_AndKeepsTheSession()
    {
        var (session, first) = Granted();

        var (check, tokens) = session.Refresh(first.Refresh, "stamp-1", At.AddDays(30));

        Assert.Equal(FirstPartyTokenCheck.Expired, check);
        Assert.Null(tokens);
        Assert.False(session.IsRevoked);
    }

    [Fact]
    public void Refresh_AfterTheStampChanged_RevokesTheSession_AndIssuesNothing()
    {
        var (session, first) = Granted();

        var (check, tokens) = session.Refresh(first.Refresh, "stamp-2", At.AddMinutes(5));

        Assert.Equal(FirstPartyTokenCheck.StampChanged, check);
        Assert.Null(tokens);
        Assert.Equal(DeviceSessionRevokeReason.SecurityStampChanged, session.RevokeReason);
        Assert.Null(first.Refresh.RotatedAt);
    }

    [Fact]
    public void CheckAccess_IsValidWhileTheStampHolds_AndStopsTheMomentItChanges()
    {
        var (session, tokens) = Granted();

        Assert.Equal(FirstPartyTokenCheck.Valid, session.CheckAccess(tokens.Access, "stamp-1", At.AddMinutes(10)));
        Assert.Equal(At.AddMinutes(10), session.LastUsedAt);

        Assert.Equal(FirstPartyTokenCheck.StampChanged, session.CheckAccess(tokens.Access, "stamp-2", At.AddMinutes(11)));
        Assert.Equal(FirstPartyTokenCheck.Revoked, session.CheckAccess(tokens.Access, "stamp-2", At.AddMinutes(12)));
    }

    [Fact]
    public void CheckAccess_AfterAnHour_IsExpired()
    {
        var (session, tokens) = Granted();

        Assert.Equal(FirstPartyTokenCheck.Expired, session.CheckAccess(tokens.Access, "stamp-1", At.AddHours(1)));
    }

    [Fact]
    public void Revoke_IsIdempotent_AndKeepsTheFirstReason()
    {
        var (session, tokens) = Granted();

        session.Revoke(DeviceSessionRevokeReason.SignedOut, At.AddMinutes(1));
        session.Revoke(DeviceSessionRevokeReason.EndedByPerson, At.AddMinutes(2));

        Assert.Equal(DeviceSessionRevokeReason.SignedOut, session.RevokeReason);
        Assert.Equal(At.AddMinutes(1), session.RevokedAt);
        Assert.Single(session.DomainEvents);
        Assert.Equal(FirstPartyTokenCheck.Revoked, session.CheckAccess(tokens.Access, "stamp-1", At.AddMinutes(3)));
    }

    [Fact]
    public void ATokenOfAnotherSession_IsNotTheseSessionsToCheck()
    {
        var (session, _) = Granted();
        var (_, other) = Granted();

        Assert.Throws<ArgumentException>(() => session.CheckAccess(other.Access, "stamp-1", At));
        Assert.Throws<ArgumentException>(() => session.Refresh(other.Refresh, "stamp-1", At));
    }

    [Fact]
    public void AnAccessTokenIsNotARefreshToken_AndBackwards()
    {
        var (session, tokens) = Granted();

        Assert.Throws<ArgumentException>(() => session.Refresh(tokens.Access, "stamp-1", At));
        Assert.Throws<ArgumentException>(() => session.CheckAccess(tokens.Refresh, "stamp-1", At));
    }

    [Fact]
    public void ThePresentedHashOfAValueMatchesNoOtherValue()
        => Assert.NotEqual(FirstPartySecret.HashOf("a"), FirstPartySecret.HashOf("b"));

    [Fact]
    public void ChallengeOf_MatchesTheRfc7636Example()
        => Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            FirstPartySecret.ChallengeOf("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
}
