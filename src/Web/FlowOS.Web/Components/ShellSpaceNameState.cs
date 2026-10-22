// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Components;

// The name of the person's space for the «Меню» card (board Menu), read ONCE per circuit rather than on every opening of the sheet (owner 2026-10-22, answer 3). Scoped, so it lives as long as the
// live connection; the client it reads through opens its own child scope per call (ADR-0014), so this class holds no DbContext. `Invalidate` is for the day a rename is saved from the UI —
// no Web path renames a space today, so nothing calls it yet.
public sealed class ShellSpaceNameState
{
    private TenantId? _tenant;
    private string? _name;

    public async Task<string?> GetAsync(TenantId tenantId, Func<TenantId, Task<string?>> read)
    {
        if (_tenant == tenantId && _name is not null)
            return _name;

        _name = await read(tenantId).ConfigureAwait(false);
        _tenant = tenantId;
        return _name;
    }

    public void Invalidate() => (_tenant, _name) = (null, null);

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
