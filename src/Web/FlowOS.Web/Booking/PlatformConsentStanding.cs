// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7558, DEC-304 item 3, D28-B4 — whether a signed-in person is asked again at this booking: a newer edition of the platform terms or privacy policy is in
/// force than the newest one they agreed to (board <c>SpaceBookSignedInNewTerms</c>). What they agreed to is the newest of two acts: the edition in force when
/// their account was created (signing up is agreeing), and every <see cref="ConsentRecord"/> on their own bookings, in any space or on their own actor.
/// Lives in the composition root for the same reason as <see cref="PlatformConsentResolver"/>: it is the only layer that sees ContentHub, Booking, CRM and Identity.
/// </summary>
public interface IPlatformConsentStanding
{
    Task<bool> AsksAgainAsync(PlatformActorId person, CancellationToken cancellationToken);
}

public sealed class PlatformConsentStanding : IPlatformConsentStanding
{
    // An account older than the recorded creation time (CreatedAtUtc is null on older rows) agreed to at least the first edition.
    private const int FirstEdition = 1;

    private readonly IServiceScopeFactory _scopes;

    // ADR-0014 — BookingPage injects this: the repositories are resolved per call in their own scope.
    public PlatformConsentStanding(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<bool> AsksAgainAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var documents = services.GetRequiredService<ILegalDocumentRepository>();

        var terms = await documents.ListAsync(LegalDocumentKind.TermsOfService, cancellationToken).ConfigureAwait(false);
        var policy = await documents.ListAsync(LegalDocumentKind.PrivacyPolicy, cancellationToken).ConfigureAwait(false);
        if (InForceAt(terms, null) is not { } termsInForce || InForceAt(policy, null) is not { } policyInForce)
            return false;

        var user = await services.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(person.Value.ToString()).ConfigureAwait(false);
        var createdAt = user?.CreatedAtUtc;
        var signUp = (Terms: createdAt is { } t ? InForceAt(terms, t) ?? 0 : FirstEdition, Policy: createdAt is { } p ? InForceAt(policy, p) ?? 0 : FirstEdition);

        var records = await RecordsOfAsync(services, person, cancellationToken).ConfigureAwait(false);
        return AsksAgain(termsInForce, policyInForce, signUp.Terms, signUp.Policy, records);
    }

    /// <summary>The rule itself, apart from where its facts come from.</summary>
    public static bool AsksAgain(int termsInForce, int policyInForce, int termsAtSignUp, int policyAtSignUp, IEnumerable<ConsentRecord> records)
    {
        var agreedTerms = termsAtSignUp;
        var agreedPolicy = policyAtSignUp;
        foreach (var record in records)
        {
            agreedTerms = Math.Max(agreedTerms, record.TermsVersion);
            agreedPolicy = Math.Max(agreedPolicy, record.PolicyVersion);
        }

        return termsInForce > agreedTerms || policyInForce > agreedPolicy;
    }

    // The edition in force at a moment (null: now): the highest version that has taken effect by then. An announced one has not; a draft has no date.
    private static int? InForceAt(IReadOnlyList<LegalDocument> versions, DateTimeOffset? at) =>
        at is null
            ? versions.Where(d => d.Status == LegalDocumentStatus.Published).Select(d => (int?)d.Version.Value).Max()
            : versions.Where(d => d.Status is LegalDocumentStatus.Published or LegalDocumentStatus.Superseded && d.EffectiveFrom <= at)
                      .Select(d => (int?)d.Version.Value).Max();

    private static async Task<List<ConsentRecord>> RecordsOfAsync(IServiceProvider services, PlatformActorId person, CancellationToken cancellationToken)
    {
        var bookings = services.GetRequiredService<IBookingRepository>();
        var records = new List<ConsentRecord>();

        foreach (var client in await services.GetRequiredService<IClientRepository>().GetByLinkedActorAcrossTenantsAsync(person, cancellationToken).ConfigureAwait(false))
            records.AddRange((await bookings.GetByClientAcrossTenantsAsync(new(client.Id.Value), cancellationToken).ConfigureAwait(false))
                .Select(b => b.Consent).OfType<ConsentRecord>());

        records.AddRange((await bookings.FindByActorSubjectAsync(person, cancellationToken).ConfigureAwait(false))
            .Select(b => b.Consent).OfType<ConsentRecord>());

        return records;
    }
}
