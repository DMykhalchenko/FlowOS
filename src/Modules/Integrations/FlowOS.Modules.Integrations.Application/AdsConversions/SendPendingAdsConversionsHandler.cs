// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>
/// One pass over the waiting conversions (DEC-456, #13976). The permission and the connection are read again for every row, right before the
/// request: what was taken back since the booking is not sent.
/// </summary>
public sealed class SendPendingAdsConversionsHandler(
    IPendingAdsConversionRepository pending,
    IAdClickPermissionRepository permissions,
    IAdsConversionConnectionRepository connections,
    IAdsConversionFacts facts,
    IMetaConversionsApi api,
    ICredentialEncryptionService spaceTokens,
    IPersonCredentialEncryptionService teacherTokens,
    TimeProvider clock,
    ILogger<SendPendingAdsConversionsHandler> logger)
{
    public async Task<AdsConversionsPass> HandleAsync(CancellationToken cancellationToken)
    {
        int sent = 0, refused = 0;
        // Meta's limits and failures are met per dataset: the other owners' events still go.
        var unreachable = new HashSet<AdsRecipient>();

        foreach (var conversion in await pending.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var recipient = RecipientOf(conversion);
            if (unreachable.Contains(recipient))
                continue;

            try
            {
                switch (await SendAsync(recipient, conversion, cancellationToken).ConfigureAwait(false))
                {
                    case MetaSendOutcome.Accepted:
                        sent++;
                        break;
                    case MetaSendOutcome.Refused:
                        refused++;
                        break;
                    case MetaSendOutcome.Unreachable:
                        unreachable.Add(recipient);
                        break;
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // One row that cannot be read must not hold back everyone else's; it is tried again on the next pass, for seven days at most.
                logger.LogError(ex, "Ad conversion {EventId} could not be processed; it is tried again on the next pass.", conversion.Id);
            }
        }

        return new AdsConversionsPass(sent, refused, unreachable.Count);
    }

    // Null: nothing was asked of Meta.
    private async Task<MetaSendOutcome?> SendAsync(AdsRecipient recipient, PendingAdsConversion conversion, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var permission = await permissions.FindAsync(recipient, conversion.VisitorKey, cancellationToken).ConfigureAwait(false);
        if (permission is null || !permission.IsCurrent(now) || now - conversion.RecordedAt >= AdClickPermission.Lifetime)
        {
            await pending.DeleteAsync(conversion, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var fact = await facts.ReadAsync(recipient, conversion.Kind, conversion.SubjectId, cancellationToken).ConfigureAwait(false);
        if (fact is AdsConversionFact.Waiting)
            return null;

        if (fact is not AdsConversionFact.Happened happened
            || await connections.ReadAsync(recipient, cancellationToken).ConfigureAwait(false) is not { DatasetId: { } datasetId, AccessTokenRef: { } tokenRef })
        {
            await pending.DeleteAsync(conversion, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var outcome = TokenOf(recipient, tokenRef) is { } token
            ? await api.SendEventAsync(MetaDatasetId.Parse(datasetId), token, EventOf(conversion, happened, permission), cancellationToken).ConfigureAwait(false)
            : MetaSendOutcome.Refused;
        if (outcome is MetaSendOutcome.Unreachable)
            return outcome;

        await pending.DeleteAsync(conversion, cancellationToken).ConfigureAwait(false);

        // Rule 6: the click mark and the user agent are kept until the event is sent. Another event of the same visitor still needs them.
        if (!await pending.AnyForVisitorAsync(recipient, conversion.VisitorKey, cancellationToken).ConfigureAwait(false))
            await permissions.DeleteUsedAsync(permission, cancellationToken).ConfigureAwait(false);

        if (outcome is MetaSendOutcome.Accepted)
            await RecordSentAsync(recipient, datasetId, happened.At, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    // The event is sent and its row is gone, so a failure here loses only the line «Остання подія» and nothing is tried again.
    private async Task RecordSentAsync(AdsRecipient recipient, string datasetId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        try
        {
            await connections.RecordEventAsync(recipient, datasetId, at, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "The ad conversion was sent, but the time of the last event could not be saved.");
        }
    }

    private static MetaConversionEvent EventOf(PendingAdsConversion conversion, AdsConversionFact.Happened happened, AdClickPermission permission) => new()
    {
        Name = conversion.Kind is AdsConversionKind.Booking ? MetaConversionEvent.Schedule : MetaConversionEvent.Purchase,
        Id = conversion.Id,
        At = happened.At,
        PageAddress = happened.OwnerPage,
        ClickMark = permission.ClickMark,
        UserAgent = permission.UserAgent,
        Value = conversion.Kind is AdsConversionKind.Booking ? null : happened.PaidKopecks / 100m,
    };

    // Null when the keys that made the ciphertext are gone: no later pass can read it either.
    private string? TokenOf(AdsRecipient recipient, string tokenRef)
    {
        try
        {
            return recipient switch
            {
                AdsRecipient.Space space => spaceTokens.Decrypt(tokenRef, space.TenantId),
                AdsRecipient.Teacher teacher => teacherTokens.Decrypt(tokenRef, teacher.ActorId),
                _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
            };
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static AdsRecipient RecipientOf(PendingAdsConversion conversion) => conversion switch
    {
        SpacePendingAdsConversion space => new AdsRecipient.Space(space.TenantId),
        TeacherPendingAdsConversion teacher => new AdsRecipient.Teacher(teacher.ActorId),
        _ => throw new ArgumentOutOfRangeException(nameof(conversion)),
    };
}

/// <param name="Unreachable">How many recipients' events wait for the next pass because Meta did not answer.</param>
public sealed record AdsConversionsPass(int Sent, int Refused, int Unreachable);
