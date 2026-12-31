// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

// Connects a teacher's own dataset, or replaces the dataset and token of a live connection. The key «Підключити» stands under the terms: pressing it accepts them.
// A class, not a record: a record would print the token in its ToString.
public sealed class ConnectTeacherAdsConversionsCommand(PlatformActorId actorId, string? datasetId, string? accessToken, DateTimeOffset now)
{
    public PlatformActorId ActorId { get; } = actorId;
    public string? DatasetId { get; } = datasetId;
    public string? AccessToken { get; } = accessToken;
    public DateTimeOffset Now { get; } = now;
}

public sealed class ConnectTeacherAdsConversionsHandler
{
    private readonly IAdsConversionConnectionRepository _connections;
    private readonly AdsConversionTokenGate _gate;
    private readonly IPersonCredentialEncryptionService _encryption;

    public ConnectTeacherAdsConversionsHandler(
        IAdsConversionConnectionRepository connections, AdsConversionTokenGate gate, IPersonCredentialEncryptionService encryption)
    {
        _connections = connections;
        _gate = gate;
        _encryption = encryption;
    }

    public async Task HandleAsync(ConnectTeacherAdsConversionsCommand command, CancellationToken cancellationToken)
    {
        var datasetId = MetaDatasetId.Parse(command.DatasetId);
        var token = await _gate.EnsureUsableAsync(datasetId, command.AccessToken, cancellationToken).ConfigureAwait(false);

        var connection = await _connections.FindForTeacherAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (connection is null)
        {
            connection = TeacherAdsConversionConnection.For(command.ActorId);
            _connections.Add(connection);
        }

        connection.Connect(
            datasetId,
            _encryption.Encrypt(token, command.ActorId),
            AcceptedProcessingTerms.Accept(AdsConversionTerms.CurrentVersion, command.ActorId.Value, command.Now),
            command.Now);

        if (!await _connections.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.AdsConversions.ChangedMeanwhile);
    }
}
