// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

public sealed class ConversationsDbContext : DbContext
{
    /// <summary>One conversation per unordered pair, held by the database: two first sends can both pass the application's read.</summary>
    public const string PairIndexName = "ux_conversations_pair";

    /// <summary>D52-X60: one welcome of each kind per thread, held by the database — an outbox consumer is delivered at least once.</summary>
    public const string WelcomeIndexName = "ux_messages_conversation_welcome";

    /// <summary>One title per owner, case-insensitively, held by the database: two saves of one title can both pass the application's read.</summary>
    public const string TemplateTitleIndexName = "ux_user_message_templates_owner_title";

    /// <summary>One team chat per space, held by the database: two first messages of a space can both pass the application's read.</summary>
    public const string TeamSpaceIndexName = "ux_team_conversations_space";

    /// <summary>The key of a reader's mark in a chat: two first marks of one reader can both pass the application's read.</summary>
    public const string TeamReadMarkKeyName = "PK_team_read_marks";

    public ConversationsDbContext(DbContextOptions<ConversationsDbContext> options) : base(options) { }

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageReport> MessageReports => Set<MessageReport>();
    public DbSet<UserMessageTemplate> UserMessageTemplates => Set<UserMessageTemplate>();
    public DbSet<TeamConversation> TeamConversations => Set<TeamConversation>();
    public DbSet<TeamMessage> TeamMessages => Set<TeamMessage>();
    public DbSet<TeamReadMark> TeamReadMarks => Set<TeamReadMark>();
    public DbSet<TeamChatNotificationSetting> TeamChatSettings => Set<TeamChatNotificationSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Conversation>(b =>
        {
            b.ToTable("conversations", "conversations");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new ConversationId(raw))
             .HasColumnName("id");

            // A party is one column, «Kind:Id» (PartyColumn): the pair is stored in the canonical order
            // (ConversationParty.CompareTo), so «A with B» and «B with A» are one row, and the unique index below is a real,
            // snapshot-visible one.
            b.Property(c => c.PartyA).HasConversion(PartyColumn.Converter).HasColumnName("party_a").HasMaxLength(PartyColumn.MaxLength);
            b.Property(c => c.PartyB).HasConversion(PartyColumn.Converter).HasColumnName("party_b").HasMaxLength(PartyColumn.MaxLength);

            b.Property(c => c.StartedAt).HasColumnName("started_at");
            b.Property(c => c.LastMessageAt).HasColumnName("last_message_at");
            b.Property(c => c.ReadUpToA).HasColumnName("read_up_to_a");
            b.Property(c => c.ReadUpToB).HasColumnName("read_up_to_b");
            b.Property(c => c.ErasedA).HasColumnName("erased_a");
            b.Property(c => c.ErasedB).HasColumnName("erased_b");
            b.Property(c => c.BlockedAtA).HasColumnName("blocked_at_a");
            b.Property(c => c.BlockedAtB).HasColumnName("blocked_at_b");
            b.Property(c => c.SupportClosedAt).HasColumnName("support_closed_at");
            b.Property(c => c.SupportTaskNumber).HasColumnName("support_task_number");

            // Mapping hygiene (#3187): a List<object> is not a column. The outbox interceptor reads the events off the tracked
            // instance at SaveChanges, so ignoring the column still publishes them.
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(c => new { c.PartyA, c.PartyB }).IsUnique().HasDatabaseName(PairIndexName);
            // «The conversations this party is in» is asked from either side of the pair; the unique index serves side A.
            b.HasIndex(c => c.PartyB).HasDatabaseName("ix_conversations_party_b");
        });

        builder.Entity<MessageReport>(b =>
        {
            b.ToTable("message_reports", "conversations");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).HasConversion(id => id.Value, raw => new MessageReportId(raw)).HasColumnName("id");
            b.Property(r => r.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(r => r.ConversationId).HasConversion(id => id.Value, raw => new ConversationId(raw)).HasColumnName("conversation_id");
            b.Property(r => r.MessageId).HasConversion(id => id!.Value.Value, raw => new MessageId(raw)).HasColumnName("message_id");
            b.Property(r => r.Reported).HasConversion(PartyColumn.Converter).HasColumnName("reported").HasMaxLength(PartyColumn.MaxLength);
            // By name, so a reason appended later never relabels a row.
            b.Property(r => r.Reason).HasConversion<string>().HasMaxLength(32).HasColumnName("reason");
            b.Property(r => r.SupportThreadId).HasConversion(id => id.Value, raw => new ConversationId(raw)).HasColumnName("support_thread_id");
            b.Property(r => r.SupportMessageId).HasConversion(id => id.Value, raw => new MessageId(raw)).HasColumnName("support_message_id");
            b.Property(r => r.CreatedAt).HasColumnName("created_at");

            b.HasIndex(r => new { r.SupportThreadId, r.CreatedAt }).HasDatabaseName("ix_message_reports_support_thread");
            b.HasIndex(r => r.ActorId).HasDatabaseName("ix_message_reports_actor_id");
        });

        builder.Entity<UserMessageTemplate>(b =>
        {
            b.ToTable("user_message_templates", "conversations");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new UserMessageTemplateId(raw))
             .HasColumnName("id");
            // The owner is one column like a conversation's party; every read of this table is BY OWNER, so the owner leads the indexes.
            b.Property(t => t.Owner).HasConversion(PartyColumn.Converter).HasColumnName("owner").HasMaxLength(PartyColumn.MaxLength);
            b.Property(t => t.Title).HasColumnName("title").HasMaxLength(TemplateTitle.MaxTextElements * 4);
            b.Property(t => t.TitleKey).HasColumnName("title_key").HasMaxLength(TemplateTitle.MaxTextElements * 4);
            // Unbounded `text`: the limit lives in the domain (TemplateBody, which is MessageText's), where it counts what a person sees.
            b.Property(t => t.Body).HasColumnName("body");
            b.Property(t => t.CreatedAt).HasColumnName("created_at");
            b.Property(t => t.UpdatedAt).HasColumnName("updated_at");
            b.Ignore(t => t.DomainEvents);

            b.HasIndex(t => new { t.Owner, t.TitleKey }).IsUnique().HasDatabaseName(TemplateTitleIndexName);
        });

        builder.Entity<Message>(b =>
        {
            // The two context columns are set together or not at all; the domain builds them that way and the database holds it too.
            b.ToTable("messages", "conversations", t => t.HasCheckConstraint(
                "ck_messages_context_both_or_neither", "(context_kind IS NULL) = (context_id IS NULL)"));
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new MessageId(raw))
             .HasColumnName("id");
            b.Property(m => m.ConversationId)
             .HasConversion(id => id.Value, raw => new ConversationId(raw))
             .HasColumnName("conversation_id");
            b.Property(m => m.Author)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("author_id");
            b.Property(m => m.OnBehalfOf).HasConversion(PartyColumn.Converter).HasColumnName("on_behalf").HasMaxLength(PartyColumn.MaxLength);
            // Unbounded `text`: the limit lives in the domain (MessageText, D24-Q8), where it counts what a person sees as one sign.
            b.Property(m => m.Text).HasColumnName("text");
            b.Property(m => m.SentAt).HasColumnName("sent_at");
            b.Property(m => m.IsRedacted).HasColumnName("is_redacted");
            // What the message is about (D24-C1): an opaque kind and id, both set or both null. Never resolved here.
            b.Property(m => m.ContextKind).HasColumnName("context_kind").HasMaxLength(MessageContext.MaxKindLength);
            b.Property(m => m.ContextId).HasColumnName("context_id");
            b.Ignore(m => m.Context);
            // D52-X60: stored as its name, so a value appended later never relabels a row; every row before the column is a Regular one.
            b.Property(m => m.Kind).HasConversion<string>().HasColumnName("kind").HasMaxLength(32);
            b.Ignore(m => m.DomainEvents);

            // A message belongs to a conversation of this module: referential integrity, and no cascade — nothing deletes a thread.
            b.HasOne<Conversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Restrict);
            // A page is «newest first, strictly older than a cursor (SentAt, Id)».
            b.HasIndex(m => new { m.ConversationId, m.SentAt, m.Id })
             .IsDescending(false, true, true)
             .HasDatabaseName("ix_messages_conversation_page");
            b.HasIndex(m => m.Author).HasDatabaseName("ix_messages_author_id");
            b.HasIndex(m => new { m.ConversationId, m.Kind })
             .IsUnique()
             .HasFilter("kind <> 'Regular'")
             .HasDatabaseName(WelcomeIndexName);
        });

        // DEC-397 — the team chat of a space. Tenant-owned: every table carries tenant_id and every read filters by it.
        builder.Entity<TeamConversation>(b =>
        {
            b.ToTable("team_conversations", "conversations");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasConversion(id => id.Value, raw => new TeamConversationId(raw)).HasColumnName("id");
            b.Property(c => c.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(c => c.StartedAt).HasColumnName("started_at");
            b.Property(c => c.LastMessageAt).HasColumnName("last_message_at");
            b.Ignore(c => c.DomainEvents);

            b.HasIndex(c => c.TenantId).IsUnique().HasDatabaseName(TeamSpaceIndexName);
        });

        builder.Entity<TeamChatNotificationSetting>(b =>
        {
            // A person's own choice (DEC-397 item 6), keyed by the person alone: platform-owned, never a tenant's. The level is stored as its NAME so a value can be added without renumbering.
            b.ToTable("team_chat_settings", "conversations");
            b.HasKey(x => x.ActorId);
            b.Property(x => x.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("actor_id");
            b.Property(x => x.Level).HasConversion<string>().HasMaxLength(16).HasColumnName("level");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        builder.Entity<TeamMessage>(b =>
        {
            b.ToTable("team_messages", "conversations", t => t.HasCheckConstraint(
                "ck_team_messages_context_both_or_neither", "(context_kind IS NULL) = (context_id IS NULL)"));
            b.HasKey(m => m.Id);
            b.Property(m => m.Id).HasConversion(id => id.Value, raw => new MessageId(raw)).HasColumnName("id");
            b.Property(m => m.ConversationId).HasConversion(id => id.Value, raw => new TeamConversationId(raw)).HasColumnName("conversation_id");
            b.Property(m => m.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(m => m.Author).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("author_id");
            b.Property(m => m.OnBehalfOfSpace).HasColumnName("on_behalf_of_space");
            b.Property(m => m.Text).HasColumnName("text");
            b.Property(m => m.SentAt).HasColumnName("sent_at");
            b.Property(m => m.IsRedacted).HasColumnName("is_redacted");
            b.Property(m => m.ContextKind).HasColumnName("context_kind").HasMaxLength(MessageContext.MaxKindLength);
            b.Property(m => m.ContextId).HasColumnName("context_id");
            // The people the author chose to mention (DEC-397 item 6): ids, a uuid[] that is never null — the empty array is «nobody», so the push handler never has a third case.
            b.PrimitiveCollection(m => m.MentionedActorIds).HasColumnName("mentioned_actor_ids").HasColumnType("uuid[]").HasDefaultValueSql("'{}'::uuid[]");
            b.Ignore(m => m.Context);

            b.HasOne<TeamConversation>().WithMany().HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Restrict);
            // A page is «newest first, strictly older than a cursor (SentAt, Id)», inside one chat of one space.
            b.HasIndex(m => new { m.ConversationId, m.SentAt, m.Id }).IsDescending(false, true, true).HasDatabaseName("ix_team_messages_conversation_page");
            b.HasIndex(m => m.Author).HasDatabaseName("ix_team_messages_author_id");
        });

        builder.Entity<TeamReadMark>(b =>
        {
            b.ToTable("team_read_marks", "conversations");
            b.HasKey(r => new { r.ConversationId, r.Reader });
            b.Property(r => r.ConversationId).HasConversion(id => id.Value, raw => new TeamConversationId(raw)).HasColumnName("conversation_id");
            b.Property(r => r.TenantId).HasConversion(id => id.Value, raw => new TenantId(raw)).HasColumnName("tenant_id");
            b.Property(r => r.Reader).HasConversion(id => id.Value, raw => new PlatformActorId(raw)).HasColumnName("reader_id");
            b.Property(r => r.ReadUpTo).HasColumnName("read_up_to");
            b.HasOne<TeamConversation>().WithMany().HasForeignKey(r => r.ConversationId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
