// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Domain.Entities;

/// <summary>#5304 — everything the MINTING BROWSER may be told about a sign-in code while it waits for
/// the bot half to happen, and nothing more.</summary>
/// <remarks>
/// Three answers rather than the four states the row actually has, because the browser is asked to DO a
/// different thing in only three of them: keep waiting, finish, or start over. Unknown, spent, expired
/// and wrong-session all collapse into <see cref="Dead"/> — the same collapse
/// <c>TelegramSignInEndpoints.CompleteAsync</c> already makes when it answers every one of them with
/// `telegram_link_expired`, and for the same reason: telling them apart would turn a poll into an oracle
/// for whether a code someone is holding was ever real.
/// </remarks>
public enum TelegramSignInProgress
{
    /// <summary>The code is this browser's and still alive, but nobody has pressed Start yet — or a
    /// registration claimed it and the shared contact has not arrived.</summary>
    Waiting,

    /// <summary>Resolved and spendable: the browser may now exchange it for a session.</summary>
    Ready,

    /// <summary>Nothing this browser can finish. Start again.</summary>
    Dead,
}
