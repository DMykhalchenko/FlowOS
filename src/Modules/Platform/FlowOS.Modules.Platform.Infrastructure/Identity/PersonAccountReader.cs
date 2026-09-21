// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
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
            query = Rows().Where(u => u.NormalizedEmail == upper || u.NormalizedUserName == upper);
        }
        else if (AccountPhoneKey.TryCreate(trimmed, out var phoneKey))
        {
            // The number is stored in more than one form, and the account KEY is UserName, not PhoneNumber:
            // matching either alone is the flowos-ops#1984 near-miss.
            kind = PlatformAdminLookupKind.Phone;
            var forms = phoneKey.EquivalentStoredForms();
            query = Rows().Where(u => forms.Contains(u.PhoneNumber!) || forms.Contains(u.UserName!));
        }
        else
        {
            kind = PlatformAdminLookupKind.AccountKey;
            query = Rows().Where(u => u.NormalizedUserName == upper);
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await query.OrderBy(u => u.Id).Take(cap).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PersonLookupResult(kind, [.. rows.Select(ToAccount)], total);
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
            .Select(g => new DuplicatePhone(PhoneMask.Phone(g.Key), [.. g.Select(ToAccount)]))
            .OrderBy(d => d.PhoneMasked, StringComparer.Ordinal)];
    }

    private IQueryable<Row> Rows() => _db.Users.AsNoTracking().Select(u => new Row
    {
        Id = u.Id,
        UserName = u.UserName,
        NormalizedUserName = u.NormalizedUserName,
        Email = u.Email,
        NormalizedEmail = u.NormalizedEmail,
        PhoneNumber = u.PhoneNumber,
        PhoneNumberConfirmed = u.PhoneNumberConfirmed,
        HasPassword = u.PasswordHash != null,
    });

    private static string Canonical(string phone)
        => AccountPhoneKey.TryCreate(phone, out var key) ? key.Value : phone.Trim();

    private static PersonAccount ToAccount(Row r)
    {
        var shape = r.UserName is null ? AccountKeyShape.Other
            : r.UserName.Contains('@', StringComparison.Ordinal) ? AccountKeyShape.Email
            : AccountPhoneKey.TryCreate(r.UserName, out _) ? AccountKeyShape.Phone
            : AccountKeyShape.Other;

        return new PersonAccount(
            r.Id,
            shape,
            string.IsNullOrEmpty(r.Email) ? null : r.Email,
            string.IsNullOrEmpty(r.PhoneNumber) ? null : PhoneMask.Phone(Canonical(r.PhoneNumber)),
            r.PhoneNumberConfirmed,
            r.HasPassword);
    }

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string? UserName { get; init; }
        public string? NormalizedUserName { get; init; }
        public string? Email { get; init; }
        public string? NormalizedEmail { get; init; }
        public string? PhoneNumber { get; init; }
        public bool PhoneNumberConfirmed { get; init; }
        public bool HasPassword { get; init; }
    }
}
