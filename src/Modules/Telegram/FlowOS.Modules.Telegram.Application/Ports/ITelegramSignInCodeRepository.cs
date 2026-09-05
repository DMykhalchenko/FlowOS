// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

/// #5136 — the sign-in door's codes. Like <see cref="IPlatformTelegramBindingRepository"/> every method
/// here is deliberately without a <c>TenantId</c>, and unlike it, also without an actor: at issue time
/// nobody is signed in, which is the whole reason this code exists separately from the other three.
///
/// <para>Deliberately NARROW. There is no "list by actor", no "find the newest for this Telegram user",
/// no bulk read — a sign-in code is addressed by the one thing that names it, and every extra way to
/// reach a row is another way to reach SOMEONE ELSE'S row. The one lookup that exists takes the code,
/// which is only half the claim; the session secret is checked by the aggregate, never here, so no
/// query can be written that finds a row by the secret and skips that check.</para>
public interface ITelegramSignInCodeRepository
{
    Task AddAsync(TelegramSignInCode code, CancellationToken cancellationToken);

    /// <summary>The row a deep link or a returning browser names. Null when the code is unknown —
    /// which a caller must treat exactly like an expired or spent one, and never distinguish out loud:
    /// telling an unknown code apart from a known one turns this into an oracle for guessing codes.
    /// </summary>
    Task<TelegramSignInCode?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
