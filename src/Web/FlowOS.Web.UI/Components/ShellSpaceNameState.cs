// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Components;

// The name and the logo of the person's space — the «Меню» card (board Menu) and the plate above a space screen — read ONCE per circuit rather than on every opening of the sheet (owner 2026-10-22, answer 3). Scoped, so it lives as long as the
// live connection; the client it reads through opens its own child scope per call (ADR-0014), so this class holds no DbContext. `Invalidate` is for the day a rename is saved from the UI —
// no Web path renames a space today, so nothing calls it yet.
public sealed class ShellSpaceNameState
{
    private TenantId? _tenant;
    private SpaceMark? _mark;

    public async Task<SpaceMark?> GetAsync(TenantId tenantId, Func<TenantId, Task<SpaceMark?>> read)
    {
        if (_tenant == tenantId && _mark is not null)
            return _mark;

        _mark = await read(tenantId).ConfigureAwait(false);
        _tenant = tenantId;
        return _mark;
    }

    public void Invalidate() => (_tenant, _mark) = (null, null);

    // The monogram of the board: the first letters of the first two WORDS of the name — a word has a letter or a digit in it, so a separator standing alone («Демо-стенд · перевірка») is not the second word.
    public static string Monogram(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(w => w.Any(char.IsLetterOrDigit)).ToArray();
        return words.Length switch
        {
            0 => "?",
            1 => char.ToUpperInvariant(words[0].First(char.IsLetterOrDigit)).ToString(),
            _ => string.Concat(char.ToUpperInvariant(words[0].First(char.IsLetterOrDigit)), char.ToUpperInvariant(words[1].First(char.IsLetterOrDigit))),
        };
    }
}

// LogoRef is the opaque media key of Tenant.LogoRef, never a URL — the surface composes `/media/{ref}` itself.
public sealed record SpaceMark(string Name, string? LogoRef);
