// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.SignInProviders;

// DEC-321 (D37-I2, K-I2) — the platform's flag «verified» for one outside sign-in provider. A sign-in button is
// shown only when the platform verified the provider AND the space enabled it, so a provider that does not
// work yet (Facebook in the development mode of Meta) shows no button anywhere.
//
// Platform-global (IPlatformGlobal, DEC-075): the flag belongs to the platform, not to a space or a person. It
// carries NO operator — who set it and why is the operator audit entry's (ADR-0022), staged in the same save;
// the row keeps only the state, the reason and the moment, so the guard on global scope has nothing to allow.
// The key IS the provider, so a second row for one provider cannot exist.
public sealed class SignInProviderVerification : IPlatformGlobal
{
    public const int MinReasonLength = 10;
    public const int MaxReasonLength = 500;

    public SignInProviderKind Provider { get; private set; }
    public bool IsVerified { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset ChangedAtUtc { get; private set; }

    private SignInProviderVerification() { }

    public static SignInProviderVerification Verify(SignInProviderKind provider, string reason, DateTimeOffset now)
    {
        var verification = new SignInProviderVerification { Provider = provider };
        verification.MarkVerified(reason, now);
        return verification;
    }

    // A provider verified by default (no row, SignInProviderDefaults) is withdrawn by writing its first row already withdrawn.
    public static SignInProviderVerification Withdrawn(SignInProviderKind provider, string reason, DateTimeOffset now)
    {
        if (!SignInProviderDefaults.VerifiedWithoutRow(provider))
            throw new InvalidOperationException(SignInProviderErrors.NotVerified);

        return new SignInProviderVerification { Provider = provider, IsVerified = false, Reason = RequireReason(reason), ChangedAtUtc = now };
    }

    public void MarkVerified(string reason, DateTimeOffset now)
    {
        var trimmed = RequireReason(reason);
        if (IsVerified)
            throw new InvalidOperationException(SignInProviderErrors.AlreadyVerified);

        IsVerified = true;
        Reason = trimmed;
        ChangedAtUtc = now;
    }

    public void Withdraw(string reason, DateTimeOffset now)
    {
        var trimmed = RequireReason(reason);
        if (!IsVerified)
            throw new InvalidOperationException(SignInProviderErrors.NotVerified);

        IsVerified = false;
        Reason = trimmed;
        ChangedAtUtc = now;
    }

    private static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (trimmed is null || trimmed.Length < MinReasonLength || trimmed.Length > MaxReasonLength)
            throw new InvalidOperationException(SignInProviderErrors.ReasonRequired);
        return trimmed;
    }
}
