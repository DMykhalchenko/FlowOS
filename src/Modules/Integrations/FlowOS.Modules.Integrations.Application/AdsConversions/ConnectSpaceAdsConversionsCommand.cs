// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

// Connects a space, or replaces the dataset and token of a live connection. The key «Підключити» stands under the terms: pressing it accepts them.
// A class, not a record: a record would print the token in its ToString.
public sealed class ConnectSpaceAdsConversionsCommand(TenantId tenantId, PlatformActorId actorId, string? datasetId, string? accessToken, DateTimeOffset now)
{
    public TenantId TenantId { get; } = tenantId;
    public PlatformActorId ActorId { get; } = actorId;
    public string? DatasetId { get; } = datasetId;
    public string? AccessToken { get; } = accessToken;
    public DateTimeOffset Now { get; } = now;
}

public sealed class ConnectSpaceAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;
    private readonly ISpaceAuthority _authority;
    private readonly AdsConversionTokenGate _gate;
    private readonly ICredentialEncryptionService _encryption;

    public ConnectSpaceAdsConversionsHandler(
        IAdsConversionConnectionRepository connections, ISpaceAuthority authority, AdsConversionTokenGate gate, ICredentialEncryptionService encryption)
    {
        _connections = connections;
        _authority = authority;
        _gate = gate;
        _encryption = encryption;
    }

    public async Task HandleAsync(ConnectSpaceAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(command.ActorId, command.TenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.NotAllowed);

        var datasetId = MetaDatasetId.Parse(command.DatasetId);
        var token = await _gate.EnsureUsableAsync(datasetId, command.AccessToken, cancellationToken).ConfigureAwait(false);

        var connection = await _connections.FindForSpaceAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (connection is null)
        {
            connection = SpaceAdsConversionConnection.For(command.TenantId);
            _connections.Add(connection);
        }

        connection.Connect(
            datasetId,
            _encryption.Encrypt(token, command.TenantId),
            AcceptedProcessingTerms.Accept(AdsConversionTerms.CurrentVersion, command.ActorId.Value, command.Now),
            command.Now);

        if (!await _connections.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.ChangedMeanwhile);
    }
}
