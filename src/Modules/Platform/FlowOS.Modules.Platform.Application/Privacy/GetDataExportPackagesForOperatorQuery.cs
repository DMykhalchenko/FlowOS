// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// The operator's view of the machine half of a data-export request (#5986): what became of each package,
/// so a request still open in the queue can be told apart as building, failed or built-and-never-sent.
/// </summary>
/// <remarks>
/// State and metadata only. The delivery token, the link, the artefact key and anything inside the archive
/// are deliberately absent from <see cref="DataExportPackageOperatorItem"/> — the link is a credential to a
/// complete personal dossier, and this list is read by every operator.
/// </remarks>
public sealed record GetDataExportPackagesForOperatorQuery(DateTimeOffset Now);

/// <summary>What the store knows about a package, before the clock is applied.</summary>
public sealed record DataExportPackageOperatorRow(
    Guid PackageId,
    Guid PrivacyRequestId,
    string? SubjectEmail,
    DataExportPackageStatus Status,
    bool RequestOpen,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? BuiltAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    string? FailureReason,
    int? LinkUseCount,
    int? LinkMaxUses);

/// <param name="IsStalled">Built, no delivery verdict, and past <see cref="DataExportDeliveryStallTimeout"/> — the sweep has not failed it yet.</param>
/// <param name="NeedsAttention">A human still owes something: failed or stalled, and its request is still open.</param>
public sealed record DataExportPackageOperatorItem(
    Guid PackageId,
    Guid PrivacyRequestId,
    string? SubjectEmail,
    string Status,
    bool IsStalled,
    bool NeedsAttention,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? BuiltAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    string? FailureReason,
    int? LinkUseCount,
    int? LinkMaxUses);

public interface IDataExportPackageOperatorReader
{
    /// <summary>Every package not yet delivered, plus those delivered since <paramref name="deliveredSince"/>, newest request first.</summary>
    Task<IReadOnlyList<DataExportPackageOperatorRow>> GetAsync(
        DateTimeOffset deliveredSince, int limit, CancellationToken cancellationToken);
}

public sealed class GetDataExportPackagesForOperatorQueryHandler
{
    public const int Limit = 200;
    private static readonly TimeSpan DeliveredWindow = TimeSpan.FromDays(30);

    private readonly IDataExportPackageOperatorReader _reader;

    public GetDataExportPackagesForOperatorQueryHandler(IDataExportPackageOperatorReader reader) => _reader = reader;

    public async Task<IReadOnlyList<DataExportPackageOperatorItem>> HandleAsync(
        GetDataExportPackagesForOperatorQuery query, CancellationToken cancellationToken)
    {
        var rows = await _reader.GetAsync(query.Now - DeliveredWindow, Limit, cancellationToken).ConfigureAwait(false);

        // Read from the constant the stall sweep uses, so this list and the sweep cannot disagree about
        // what "stalled" means.
        var stalledBefore = query.Now - DataExportDeliveryStallTimeout.Value;

        return
        [
            .. rows
                .Select(r =>
                {
                    var stalled = r.Status is DataExportPackageStatus.Built && r.BuiltAtUtc < stalledBefore;
                    var broken = stalled || r.Status is DataExportPackageStatus.Failed;
                    return new DataExportPackageOperatorItem(
                        r.PackageId, r.PrivacyRequestId, r.SubjectEmail, r.Status.ToString(), stalled,
                        NeedsAttention: broken && r.RequestOpen,
                        r.RequestedAtUtc, r.BuiltAtUtc, r.DeliveredAtUtc, r.FailureReason, r.LinkUseCount, r.LinkMaxUses);
                })
                .OrderByDescending(i => i.NeedsAttention)
                .ThenByDescending(i => i.RequestedAtUtc),
        ];
    }
}
