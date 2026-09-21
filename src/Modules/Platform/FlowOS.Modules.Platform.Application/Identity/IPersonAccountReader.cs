// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

/// #5879 — the operator's read of who answers to a person. Read-only by construction: no method mutates an
/// account, a key, a number or a binding, because merge vs retire is an undecided product question (#5878).
public interface IPersonAccountReader
{
    /// <summary>Accounts answering to a phone, an email or an account key. Capped; says when it truncated.</summary>
    Task<PersonLookupResult> FindAsync(string term, int cap, CancellationToken cancellationToken);

    /// <summary>The accounts with exactly these ids; an id with no account is simply absent.</summary>
    Task<IReadOnlyList<PersonAccount>> FindByIdsAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken);

    /// <summary>Numbers held by more than one account, matched across every stored form of the number.</summary>
    Task<IReadOnlyList<DuplicatePhone>> ListDuplicatePhonesAsync(CancellationToken cancellationToken);
}
