// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

internal sealed class PersonAccountReader : IPersonAccountReader
{
    private readonly PlatformDbContext _db;

    public PersonAccountReader(PlatformDbContext db) => _db = db;

    public async Task<PersonLookupResult> FindAsync(string term, int cap, CancellationToken cancellationToken)
    {
        var trimmed = (term ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return new PersonLookupResult(PlatformAdminLookupKind.AccountKey, [], 0);

        var upper = trimmed.ToUpperInvariant();
        IQueryable<Row> query;
        PlatformAdminLookupKind kind;

        if (trimmed.Contains('@', StringComparison.Ordinal))
        {
            kind = PlatformAdminLookupKind.Email;
            query = Rows().Where(u => u.NormalizedEmail == upper || u.NormalizedKey == upper);
        }
        else if (IsPhoneTail(trimmed) && !AccountPhoneKey.TryCreate(trimmed, out _))
        {
            // DEC-318 (#7579): the last digits of a number are enough to find the account; the full number is never shown (the row
            // carries the mask). The number is stored in more than one form but always ENDS with its own digits, so the tail is
            // matched against both the number and the key.
            kind = PlatformAdminLookupKind.Phone;
            query = Rows().Where(u => (u.PhoneNumber != null && u.PhoneNumber.EndsWith(trimmed)) || (u.Key != null && u.Key.EndsWith(trimmed)));
        }
        else if (AccountPhoneKey.TryCreate(trimmed, out var phoneKey))
        {
            // The number is stored in more than one form, and the account KEY is UserName, not PhoneNumber:
            // matching either alone is the flowos-ops#1984 near-miss.
            kind = PlatformAdminLookupKind.Phone;
            var forms = phoneKey.EquivalentStoredForms();
            query = Rows().Where(u => forms.Contains(u.PhoneNumber!) || forms.Contains(u.Key!));
        }
        else
        {
            kind = PlatformAdminLookupKind.AccountKey;
            query = Rows().Where(u => u.NormalizedKey == upper);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderBy(u => u.NormalizedKey).ThenBy(u => u.Id).Take(cap).ToListAsync(cancellationToken).ConfigureAwait(false); // #11449 — by the key the operator typed, so the first N of a wide match are the same N on every read
        return new PersonLookupResult(kind, [.. rows.Select(ToAccount)], total);
    }

    public async Task<IReadOnlyList<PersonAccount>> FindByIdsAsync(
        IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken)
    {
        if (accountIds.Count == 0)
            return [];

        var rows = await Rows().Where(u => accountIds.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(ToAccount)];
    }

    // Grouped in memory over five columns: PhoneNumber has no unique constraint and a number is stored in
    // several equivalent forms, so a SQL GROUP BY on the column would miss exactly the pairs this exists
    // to find. Bounded by the number of accounts that hold a number at all.
    public async Task<IReadOnlyList<DuplicatePhone>> ListDuplicatePhonesAsync(CancellationToken cancellationToken)
    {
        var rows = await Rows().Where(u => u.PhoneNumber != null && u.PhoneNumber != string.Empty)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows
            .GroupBy(r => Canonical(r.PhoneNumber!))
            .Where(g => g.Select(r => r.Id).Distinct().Count() > 1)
            .Select(g => new DuplicatePhone(PhoneMask.Phone(g.Key), [.. g.OrderBy(r => r.NormalizedKey, StringComparer.Ordinal).ThenBy(r => r.Id).Select(ToAccount)]))
            .OrderBy(d => d.PhoneMasked, StringComparer.Ordinal)
            .ThenBy(d => d.Accounts[0].AccountId)]; // #11449 — members by key then id; two numbers that mask alike by their first member
    }

    // Four to eight digits and nothing else: fewer would name half the platform, more is a number (or an attempt at one).
    private static bool IsPhoneTail(string term) => term.Length is >= 4 and <= 8 && term.All(char.IsAsciiDigit);

    private IQueryable<Row> Rows() => _db.Users.AsNoTracking().Select(u => new Row
    {
        Id = u.Id,
        Key = u.UserName,
        NormalizedKey = u.NormalizedUserName,
        Email = u.Email,
        NormalizedEmail = u.NormalizedEmail,
        PhoneNumber = u.PhoneNumber,
        PhoneConfirmed = u.PhoneNumberConfirmed,
        HasPassword = u.PasswordHash != null,
        OperatorLockKind = u.OperatorLockKind,
        OperatorLockReason = u.OperatorLockReason,
        InternalReason = u.InternalAccountReason,
        EmailConfirmed = u.EmailConfirmed,
    });

    private static string Canonical(string phone)
        => AccountPhoneKey.TryCreate(phone, out var key) ? key.Value : phone.Trim();

    private static PersonAccount ToAccount(Row r)
    {
        var shape = r.Key is null ? AccountKeyShape.Other
            : r.Key.Contains('@', StringComparison.Ordinal) ? AccountKeyShape.Email
            : AccountPhoneKey.TryCreate(r.Key, out _) ? AccountKeyShape.Phone
            : AccountKeyShape.Other;

        return new PersonAccount(
            r.Id,
            shape,
            // D37-G3 / DEC-315: an operator screen shows the first letter and the domain — enough to recognise an address, never to write to it.
            string.IsNullOrEmpty(r.Email) ? null : EmailMask.Mask(r.Email),
            string.IsNullOrEmpty(r.PhoneNumber) ? null : PhoneMask.Phone(Canonical(r.PhoneNumber)),
            r.PhoneConfirmed,
            r.HasPassword,
            r.OperatorLockKind,
            r.OperatorLockReason,
            r.InternalReason,
            r.EmailConfirmed);
    }

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string? Key { get; init; }
        public string? NormalizedKey { get; init; }
        public string? Email { get; init; }
        public string? NormalizedEmail { get; init; }
        public string? PhoneNumber { get; init; }
        public bool PhoneConfirmed { get; init; }
        public bool HasPassword { get; init; }
        public AccountLockKind? OperatorLockKind { get; init; }
        public string? OperatorLockReason { get; init; }
        public string? InternalReason { get; init; }
        public bool EmailConfirmed { get; init; }
    }
}
