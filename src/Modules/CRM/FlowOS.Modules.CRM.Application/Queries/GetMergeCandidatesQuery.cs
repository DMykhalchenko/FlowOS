// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// #7486 layer 9 (D52-X15) — whom the host may fold the card into, for the sheet «З ким обʼєднати?». «Схожі» first (the same
// phone, the same email, the same name), then «Усі учні» or what the search found. A card the merge would refuse is not in
// either list: another account (`crm.merge_actors_differ`), a blocked card into an unblocked one, a tombstone.
public sealed record GetMergeCandidatesQuery(TenantId TenantId, ClientId StartedFrom, string? SearchTerm, int Take = 30);

public sealed class GetMergeCandidatesQueryHandler
{
    private readonly IClientRepository _repository;

    public GetMergeCandidatesQueryHandler(IClientRepository repository) => _repository = repository;

    public async Task<MergeCandidates> HandleAsync(GetMergeCandidatesQuery query, CancellationToken cancellationToken)
    {
        var started = await _repository.FindAsync(query.StartedFrom, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (started is null || started.IsErased)
            return MergeCandidates.None;

        var similar = new List<MergeCandidate>();
        var seen = new HashSet<ClientId> { started.Id };

        void AddSimilar(IEnumerable<Client> found, MergeSimilarity reason)
        {
            foreach (var c in found)
                if (Eligible(started, c) is { } candidate && seen.Add(c.Id))
                    similar.Add(candidate with { Similarity = reason });
        }

        if (!string.IsNullOrWhiteSpace(started.Phone))
            AddSimilar(await _repository.FindByPhoneAsync(query.TenantId, started.Phone, cancellationToken).ConfigureAwait(false), MergeSimilarity.SamePhone);

        if (!string.IsNullOrWhiteSpace(started.Email))
        {
            var byEmail = await _repository.SearchAsync(query.TenantId, started.Email, 0, query.Take, cancellationToken).ConfigureAwait(false);
            AddSimilar(byEmail.Where(c => string.Equals(c.Email, started.Email, StringComparison.OrdinalIgnoreCase)), MergeSimilarity.SameEmail);
        }

        // A card made from an account may carry its whole name in the first name and nothing in the last (Client.CreateLinked).
        var nameTerm = string.IsNullOrWhiteSpace(started.LastName) ? started.FirstName : started.LastName;
        if (!string.IsNullOrWhiteSpace(nameTerm))
        {
            var byName = await _repository.SearchAsync(query.TenantId, nameTerm, 0, query.Take, cancellationToken).ConfigureAwait(false);
            AddSimilar(byName.Where(c => SameName(c, started)), MergeSimilarity.SameName);
        }

        var term = query.SearchTerm?.Trim();
        var pool = new List<Client>();
        if (!string.IsNullOrEmpty(term) && LooksLikePhone(term))
            pool.AddRange(await _repository.FindByPhoneAsync(query.TenantId, term, cancellationToken).ConfigureAwait(false));
        pool.AddRange(await _repository.SearchAsync(query.TenantId, string.IsNullOrEmpty(term) ? null : term, 0, query.Take, cancellationToken).ConfigureAwait(false));

        // A search narrows «Схожі» too: the host who typed a name is not looking for a match on another one.
        if (!string.IsNullOrEmpty(term))
            similar.RemoveAll(s => !pool.Any(p => p.Id.Value == s.Client.Id));

        var others = new List<MergeCandidate>();
        foreach (var c in pool)
            if (Eligible(started, c) is { } candidate && seen.Add(c.Id))
                others.Add(candidate);

        return new MergeCandidates(similar, others.Take(query.Take).ToList());
    }

    private static MergeCandidate? Eligible(Client started, Client other)
    {
        var (survivor, retired) = Client.MergeRoles(started, other);
        return Client.MergeRefusal(survivor, retired) is null
            ? new MergeCandidate(ClientDto.From(other), null, CandidateSurvives: ReferenceEquals(survivor, other))
            : null;
    }

    private static bool SameName(Client a, Client b) =>
        string.Equals(a.FirstName.Trim(), b.FirstName.Trim(), StringComparison.CurrentCultureIgnoreCase)
        && string.Equals(a.LastName.Trim(), b.LastName.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private static bool LooksLikePhone(string term) => term.Count(char.IsDigit) >= 5 && term.All(ch => char.IsDigit(ch) || ch is '+' or ' ' or '-' or '(' or ')');
}
