// SPDX-License-Identifier: Apache-2.0
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Privacy;

/// <summary>
/// Builds the bytes of one person's data-export dossier: a ZIP of JSON files with a manifest (#4619).
/// </summary>
/// <remarks>
/// <para>Web composition root, like every consumer in this folder — it reads the shared personal-data
/// projection and asks a module for what the projection deliberately does not hold, and no module may do
/// either (#1904).</para>
///
/// <para><b>It does not fan out across modules, and the rescope on #4619 is why.</b> The Task was written
/// around an assembler that queried five modules and composed a manifest from the answers; #4618 replaced
/// that with a projection every module writes into as its events drain, so assembly is one indexed read
/// of one table. What survives of the old design is the failure rule, not the shape: any failure here
/// fails the WHOLE package (the caller turns that into <c>Fail</c>), because an incomplete dossier handed
/// over as a complete one is a compliance defect that looks exactly like success.</para>
///
/// <para><b>Practitioner's trust history is the one direct query</b> (DEC-089): it is a rollup computed
/// from the ledger rather than a described fact an event could carry, and a raw entry names a second,
/// non-consenting actor — which is why it is exported as the rollup that query returns and nothing
/// else.</para>
/// </remarks>
public sealed class DataExportPackageAssembler
{
    // The projection is written inside the same transaction as the aggregate that raised the event, so it
    // cannot lag the data (PersonalDataRecord). What CAN lag is the actor RESOLUTION: a row describing a
    // studio's client is written with no actor and attached to the account by a background pass. So the
    // manifest states its own high-water mark rather than implying the file is current — the freshness
    // marker the #4619 rescope asked for.
    private const string ManifestEntry = "manifest.json";
    private const string TrustHistoryEntry = "practitioner.trust_history.json";
    // #4698 — the account itself. It was absent, and its absence was the sharpest half of that bug: a
    // person who holds no studio's client row (a practitioner, a host) received an archive that said
    // nothing about them at all, while the request was marked Completed.
    private const string AccountEntry = "platform.account.json";
    // #7845 (D24-Q7, D38-D1) — the person's conversations and THEIR OWN messages. Read directly, like the trust history: the
    // event that describes a message to the projection carries no text (it never does), so nothing there could hold it.
    private const string ConversationsEntry = "conversations.messages.json";
    // #7465 (DEC-271 item 4) — the private note each space keeps about the person. Read directly: the projection's crm.client
    // record is written when the client is created and the note changes afterwards, so it could never be current.
    private const string ClientNotesEntry = "crm.client_notes.json";
    private const string MarketingConsentsEntry = "crm.marketing_consents.json";
    // #7673 (R8, F11) — the profile the person keeps as a student: the disciplines they declared and the city. Read directly, because the profile changes after it was created and nothing described it to the projection.
    private const string StudentProfileEntry = "relationships.student_profile.json";
    private const int SchemaVersion = 1;

    // Indented and NOT \u-escaped. The default encoder escapes every non-ASCII character, so a Ukrainian
    // name — most names in this product — would reach the person as \u043d\u0456\u043d\u0430 in a file
    // they opened to read about themselves. UnicodeRanges.All keeps the HTML-sensitive characters escaped
    // (this is not UnsafeRelaxed) while writing the alphabet out; the archive is downloaded, never
    // embedded in a page, so nothing here is interpolated into markup.
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    private readonly OutboxDbContext _projection;
    private readonly ExportTrustHistoryHandler _trustHistory;
    private readonly ExportConversationsHandler _conversations;
    private readonly ExportClientNotesHandler _clientNotes;
    private readonly ExportMarketingConsentsHandler _marketingConsents;
    private readonly ExportStudentProfileHandler _studentProfile;
    private readonly IAccountProfileSource _account;
    private readonly TimeProvider _clock;

    public DataExportPackageAssembler(
        OutboxDbContext projection,
        ExportTrustHistoryHandler trustHistory,
        ExportConversationsHandler conversations,
        ExportClientNotesHandler clientNotes,
        ExportMarketingConsentsHandler marketingConsents,
        ExportStudentProfileHandler studentProfile,
        IAccountProfileSource account,
        TimeProvider clock)
    {
        _projection = projection;
        _trustHistory = trustHistory;
        _conversations = conversations;
        _clientNotes = clientNotes;
        _marketingConsents = marketingConsents;
        _studentProfile = studentProfile;
        _account = account;
        _clock = clock;
    }

    /// <summary>The archive for one actor. Throws rather than returning a partial one.</summary>
    public async Task<byte[]> AssembleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // Ordered the way a person reads their own history, and the way the index is laid out
        // (ix_personal_data_records_actor_occurred).
        var records = await _projection.PersonalDataRecords
            .AsNoTracking()
            .Where(r => r.ActorId == actorId)
            .OrderBy(r => r.OccurredAtUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var trustHistory = await _trustHistory
            .HandleAsync(new ExportTrustHistoryQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        // #7845 — a person's own messages are theirs to take; the counterpart's are not, and are not read.
        var conversations = await _conversations
            .HandleAsync(new ExportConversationsQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        var clientNotes = await _clientNotes
            .HandleAsync(new ExportClientNotesQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        var marketingConsents = await _marketingConsents
            .HandleAsync(new ExportMarketingConsentsQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        var studentProfile = await _studentProfile
            .HandleAsync(new ExportStudentProfileQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        // #4698 — read directly, like the trust history above and for the same reason: Identity raises no
        // domain event, so nothing describes the account to the projection.
        var account = await _account.ReadAsync(actorId, cancellationToken).ConfigureAwait(false);

        using var buffer = new MemoryStream();

        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var sections = new List<SectionManifest>();

            foreach (var section in records.GroupBy(r => r.Section, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var rows = section.Select(Render).ToList();
                Write(archive, EntryNameFor(section.Key), JsonSerializer.Serialize(rows, Json));
                sections.Add(new SectionManifest(section.Key, rows.Count));
            }

            if (account is not null)
            {
                Write(archive, AccountEntry, JsonSerializer.Serialize(account, Json));
                sections.Add(new SectionManifest("platform.account", 1));
            }

            if (!conversations.IsEmpty)
            {
                Write(archive, ConversationsEntry, JsonSerializer.Serialize(RenderConversations(conversations), Json));
                sections.Add(new SectionManifest("conversations.messages", conversations.Conversations.Count + conversations.Messages.Count + conversations.Templates.Count));
            }

            if (clientNotes.Count > 0)
            {
                Write(archive, ClientNotesEntry, JsonSerializer.Serialize(
                    clientNotes.Select(n => new { space_id = n.TenantId.Value, client_id = n.ClientId.Value, note = n.Note }), Json));
                sections.Add(new SectionManifest("crm.client_notes", clientNotes.Count));
            }

            if (marketingConsents.Count > 0)
            {
                Write(archive, MarketingConsentsEntry, JsonSerializer.Serialize(
                    marketingConsents.Select(m => new { space_id = m.TenantId.Value, client_id = m.ClientId.Value, given_at = m.GivenAtUtc, version = m.Version, channel = m.Channel?.ToString(), basis = m.Basis?.ToString(), refused_at = m.RefusedAtUtc }), Json));
                sections.Add(new SectionManifest("crm.marketing_consents", marketingConsents.Count));
            }

            if (studentProfile is not null)
            {
                Write(archive, StudentProfileEntry, JsonSerializer.Serialize(new
                {
                    display_name = studentProfile.DisplayName,
                    disciplines = studentProfile.DisciplinePreferences,
                    city = studentProfile.City,
                    share_contact_phone_with_teachers = studentProfile.ShareContactPhone,
                    share_contact_email_with_teachers = studentProfile.ShareContactEmail,
                    share_contact_phone_with_spaces = studentProfile.ShareContactPhoneWithSpaces,
                    share_contact_email_with_spaces = studentProfile.ShareContactEmailWithSpaces,
                    created_at = studentProfile.CreatedAtUtc,
                }, Json));
                sections.Add(new SectionManifest("relationships.student_profile", 1));
            }

            if (trustHistory is not null)
            {
                Write(archive, TrustHistoryEntry, JsonSerializer.Serialize(trustHistory, Json));
                sections.Add(new SectionManifest("practitioner.trust_history", 1));
            }

            Write(archive, ManifestEntry, JsonSerializer.Serialize(
                new ExportManifest(
                    SchemaVersion,
                    actorId.Value,
                    _clock.GetUtcNow(),
                    records.Count == 0 ? null : records[^1].OccurredAtUtc,
                    records.Count == 0 ? 0 : records.Max(r => r.Id),
                    sections.OrderBy(s => s.Section, StringComparer.Ordinal).ToList()),
                Json));
        }

        return buffer.ToArray();
    }

    // A party is named by its kind and id and nothing else: for a person the counterpart's id, for a space its id — never a name,
    // a phone or a message of theirs.
    private static object RenderConversations(ConversationsExport export) => new
    {
        conversations = export.Conversations.Select(c => new
        {
            id = c.Id.Value,
            with = new { kind = c.Counterpart.Kind.ToString(), id = c.Counterpart.Id },
            started_at = c.StartedAt,
            read_only = c.IsReadOnly,
            blocked_by_me = c.IsBlockedByPerson,
        }),
        messages = export.Messages.Select(m => new
        {
            id = m.Id.Value,
            conversation_id = m.ConversationId.Value,
            on_behalf_of = new { kind = m.OnBehalfOf.Kind.ToString(), id = m.OnBehalfOf.Id },
            text = m.Text,
            sent_at = m.SentAt,
        }),
        team_messages = (export.TeamMessages ?? []).Select(m => new
        {
            id = m.Id.Value,
            space_id = m.SpaceId,
            on_behalf_of_space = m.OnBehalfOfSpace,
            text = m.Text,
            sent_at = m.SentAt,
        }),
        reports = (export.Reports ?? []).Select(r => new
        {
            conversation_id = r.ConversationId.Value,
            message_id = r.MessageId?.Value,
            about = new { kind = r.Reported.Kind.ToString(), id = r.Reported.Id },
            reason = r.Reason.ToString(),
            sent_at = r.CreatedAt,
        }),
        templates = export.Templates.Select(t => new
        {
            id = t.Id.Value,
            title = t.Title,
            body = t.Body,
            created_at = t.CreatedAt,
            updated_at = t.UpdatedAt,
        }),
    };

    // A section name comes out of a database column, and here it decides a file name inside the archive.
    // Every writer today uses a dot-namespaced constant (crm.client, booking.booking), so this refuses
    // rather than sanitises: a separator would silently nest the entry in a folder, and a section called
    // "manifest" would collide with the file that describes the export. Both are defects in the
    // describing event, and the caller turns this into a failed package with the request left to a human
    // — which is the right outcome for a dossier we cannot lay out correctly.
    private static string EntryNameFor(string section)
    {
        if (section.Contains('/') || section.Contains('\\') || section.Equals("manifest", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("privacy.export_section_name_unusable");

        return $"{section}.json";
    }

    private static void Write(ZipArchive archive, string entryName, string content)
    {
        using var stream = archive.CreateEntry(entryName, CompressionLevel.Optimal).Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    // Fields is a jsonb column holding the object the describing event built, so it is spliced in as JSON
    // rather than nested as a string — a person opening their own export should not have to unescape it.
    // A row whose Fields cannot be parsed is a defect in the writer, and it throws: the caller fails the
    // whole package, which is the ruling on #4539.
    private static ExportedRecord Render(PersonalDataRecord record) => new(
        record.OccurredAtUtc,
        record.Section,
        record.SubjectKind.ToString(),
        record.SubjectId,
        record.SubjectTenantId?.Value,
        record.Origin.ToString(),
        JsonNode.Parse(record.Fields) ?? throw new InvalidOperationException("privacy.export_record_unreadable"));

    private sealed record ExportedRecord(
        DateTimeOffset OccurredAtUtc,
        string Section,
        string SubjectKind,
        Guid SubjectId,
        Guid? TenantId,
        string Origin,
        JsonNode Fields);

    private sealed record SectionManifest(string Section, int Records);

    /// <param name="ProjectionHighWaterMark">
    /// The id of the newest projected record this archive carries. It is the freshness marker: an export
    /// states how current it is instead of implying it is current. A record written for this person after
    /// this id — including one attached to their account later by the actor-resolution pass — is not in
    /// this file, and a second export would carry it.
    /// </param>
    private sealed record ExportManifest(
        int SchemaVersion,
        Guid ActorId,
        DateTimeOffset GeneratedAtUtc,
        DateTimeOffset? NewestRecordAtUtc,
        long ProjectionHighWaterMark,
        IReadOnlyList<SectionManifest> Sections);
}
