// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Privacy;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

/// <summary>Collects what one event says about itself, so the caller can persist it afterwards.</summary>
/// <remarks>
/// <para>The sink half of the double dispatch (#4618). It only collects: <c>Describe</c> is
/// synchronous because an event cannot be asked to await anything, and everything that needs a
/// database — resolving a client onto an account above all — happens after it returns. That split is
/// deliberate rather than incidental; doing the lookup inside <c>Describe</c> would put a query inside
/// the interceptor's <c>SaveChanges</c>, on the context that is mid-save.</para>
/// </remarks>
public sealed class DescribedPersonalData : IPersonalDataWriter
{
    private readonly List<Entry> _entries = [];

    public IReadOnlyList<Entry> Entries => _entries;

    public IPersonalDataRecord About(PersonalDataSubject subject, string section)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(section);

        var entry = new Entry(subject, section);
        _entries.Add(entry);
        return entry;
    }

    public sealed class Entry : IPersonalDataRecord
    {
        private readonly Dictionary<string, string?> _fields = new(StringComparer.Ordinal);

        internal Entry(PersonalDataSubject subject, string section)
        {
            Subject = subject;
            Section = section;
        }

        public PersonalDataSubject Subject { get; }

        public string Section { get; }

        public bool HasFields => _fields.Count > 0;

        public IPersonalDataRecord Field(string name, string? value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            _fields[name] = value;
            return this;
        }

        // Round-trip ISO 8601, normalised to UTC, rendered HERE rather than by each event: sixteen
        // modules formatting their own dates is sixteen chances for one export to carry three date
        // formats, and the person reading it cannot ask which one a given field is in.
        public IPersonalDataRecord Field(string name, DateTimeOffset value) =>
            Field(name, value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        public string ToJson() => JsonSerializer.Serialize(_fields);
    }
}
