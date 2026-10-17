// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Conversations.Infrastructure.Persistence;

/// <summary>
/// The store of user templates. **Every read takes the owner** — there is no «find by id alone» — so a template of another party simply
/// is not found, exactly as a conversation the reader is not in is not (INV-PRIV-003).
/// </summary>
public sealed class EfUserMessageTemplateRepository : IUserMessageTemplateRepository
{
    private const string UniqueViolation = "23505";

    private readonly ConversationsDbContext _db;

    public EfUserMessageTemplateRepository(ConversationsDbContext db) => _db = db;

    public Task<UserMessageTemplate?> FindAsync(UserMessageTemplateId id, ConversationParty owner, CancellationToken cancellationToken) =>
        _db.UserMessageTemplates.FirstOrDefaultAsync(t => t.Id == id && t.Owner == owner, cancellationToken);

    public async Task<IReadOnlyList<UserMessageTemplate>> ListAsync(ConversationParty owner, CancellationToken cancellationToken) =>
        await _db.UserMessageTemplates
            .AsNoTracking()
            .Where(t => t.Owner == owner)
            .OrderBy(t => t.TitleKey)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> CountAsync(ConversationParty owner, CancellationToken cancellationToken) =>
        _db.UserMessageTemplates.CountAsync(t => t.Owner == owner, cancellationToken);

    public Task<bool> TitleTakenAsync(ConversationParty owner, string titleKey, UserMessageTemplateId? exceptId, CancellationToken cancellationToken) =>
        _db.UserMessageTemplates.AnyAsync(
            t => t.Owner == owner && t.TitleKey == titleKey && (exceptId == null || t.Id != exceptId.Value),
            cancellationToken);

    public async Task AddAsync(UserMessageTemplate template, CancellationToken cancellationToken) =>
        await _db.UserMessageTemplates.AddAsync(template, cancellationToken).ConfigureAwait(false);

    public void Remove(UserMessageTemplate template) => _db.UserMessageTemplates.Remove(template);

    public Task RemoveAllOfAsync(ConversationParty owner, CancellationToken cancellationToken) =>
        _db.UserMessageTemplates.Where(t => t.Owner == owner).ExecuteDeleteAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg
                                           && pg.ConstraintName == ConversationsDbContext.TemplateTitleIndexName)
        {
            // Two requests chose the same title at once and this one lost: its pending change is discarded so the context is reusable.
            _db.ChangeTracker.Clear();
            throw new TemplateTitleAlreadyTakenException();
        }
    }
}
