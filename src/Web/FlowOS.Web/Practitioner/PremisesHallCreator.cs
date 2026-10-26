// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;

namespace FlowOS.Web.Practitioner;

public enum PremisesHallOutcome
{
    // The hall and its terms both exist.
    Created = 0,

    // The terms were refused BEFORE the hall existed (a bound, or the plan's rentable-halls limit): nothing was created.
    Refused = 1,

    // The hall exists and the terms were not saved: the same state as the hall made with «Без оренди» (NewSpaceQuota), reached here without the person choosing it.
    CreatedWithoutRent = 2,
}

// `Code` is the domain's typed refusal (rental_terms.*, platform.quota_exceeded.rentable_halls) for Refused, and for CreatedWithoutRent the reason the terms were not
// saved — null when the save failed for a reason that carries no code.
public sealed record PremisesHallResult(PremisesHallOutcome Outcome, Guid? HallId, string? Code);

public interface IPremisesHallCreator
{
    Task<PremisesHallResult> CreateAsync(
        TenantId tenantId, string name, int capacity, CroppedImage? photo, RentalTermsForm terms, CancellationToken cancellationToken);
}

// DEC-376 — «Створити» of the premises wizard's hall mode. The hall belongs to Scheduling and its terms to Leasing, two stores that cannot share a transaction, and a
// compensation from the Web layer is not built: the terms are CHECKED first, so a refusal creates nothing; then the hall, then the terms. If another hall took the quota
// in between, the terms are refused after the hall exists — and that is a hall without rent, said out loud, never an undone hall.
public sealed class PremisesHallCreator : IPremisesHallCreator
{
    private readonly IHostCalendarClient _halls;
    private readonly IRentalTermsClient _terms;
    private readonly ILogger<PremisesHallCreator> _logger;

    public PremisesHallCreator(IHostCalendarClient halls, IRentalTermsClient terms, ILogger<PremisesHallCreator> logger)
    {
        _halls = halls;
        _terms = terms;
        _logger = logger;
    }

    public async Task<PremisesHallResult> CreateAsync(
        TenantId tenantId, string name, int capacity, CroppedImage? photo, RentalTermsForm terms, CancellationToken cancellationToken)
    {
        try
        {
            await _terms.CheckForNewHallAsync(tenantId, terms, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new PremisesHallResult(PremisesHallOutcome.Refused, null, ex.Message);
        }

        string? photoUrl = null;
        if (photo is not null)
        {
            using var stream = new MemoryStream(photo.Bytes);
            photoUrl = await _halls.UploadHallPhotoAsync(tenantId.Value, photo.ContentType, stream, cancellationToken).ConfigureAwait(false);
        }

        var hallId = await _halls.CreateHallAsync(tenantId.Value, name, capacity, null, photoUrl, cancellationToken).ConfigureAwait(false);

        try
        {
            await StudioRentalTerms.SaveForHallAsync(_terms, tenantId, hallId, terms, cancellationToken).ConfigureAwait(false);
            return new PremisesHallResult(PremisesHallOutcome.Created, hallId, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Hall {HallId} of tenant {TenantId} was created but its rental terms were not saved", hallId, tenantId);
            return new PremisesHallResult(PremisesHallOutcome.CreatedWithoutRent, hallId, ex is InvalidOperationException && DomainErrorLocalizer.IsDomainErrorCode(ex.Message) ? ex.Message : null);
        }
    }
}
