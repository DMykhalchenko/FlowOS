// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

public enum SignInWay
{
    Phone = 0,
    Passkey = 1,
    Telegram = 2,
    Google = 3,
    Facebook = 4,
    EmailAndPassword = 5,
}

/// <summary>
/// DEC-295 item 1 (D33-S1) — the ways a person can sign in, as one fact. Any way but the last can be removed, and the
/// last cannot: a guard that counted only some of them was how the Telegram binding came to be removable while it was
/// the only door. The phone is the account key (D33-S1, board SecurityStates): it is changed by a code to the new
/// number, never removed here — which is also why a person with a confirmed phone can always remove any other way.
/// </summary>
/// <param name="PhoneConfirmed">The number is proved: the phone door works.</param>
/// <param name="Passkeys">How many keys are held; each one is a way in.</param>
/// <param name="Telegram">An active platform Telegram binding stands.</param>
/// <param name="EmailAndPassword">An address AND a password: the password door needs both.</param>
public readonly record struct SignInWays(bool PhoneConfirmed, int Passkeys, bool Telegram, bool Google, bool Facebook, bool EmailAndPassword)
{
    public const string LastWayKey = "sign_in.last_way";

    public int Count =>
        (PhoneConfirmed ? 1 : 0) + Math.Max(0, Passkeys) + (Telegram ? 1 : 0) + (Google ? 1 : 0) + (Facebook ? 1 : 0) + (EmailAndPassword ? 1 : 0);

    public bool Has(SignInWay way) => way switch
    {
        SignInWay.Phone => PhoneConfirmed,
        SignInWay.Passkey => Passkeys > 0,
        SignInWay.Telegram => Telegram,
        SignInWay.Google => Google,
        SignInWay.Facebook => Facebook,
        SignInWay.EmailAndPassword => EmailAndPassword,
        _ => false,
    };

    /// <summary>Removing a way the person does not have is not this guard's business; the phone is never removed here.</summary>
    public bool CanRemove(SignInWay way) => way != SignInWay.Phone && (!Has(way) || Count > 1);

    public void EnsureCanRemove(SignInWay way)
    {
        if (!CanRemove(way))
            throw new InvalidOperationException(LastWayKey);
    }
}
