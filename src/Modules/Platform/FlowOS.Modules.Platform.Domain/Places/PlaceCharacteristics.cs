// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Places;

public sealed class PlaceCharacteristics : ITenantOwned, IHasDomainEvents
{
    private readonly List<string> _disciplinesWelcomed = [];
    private readonly List<object> _events = [];

    public TenantId TenantId { get; private set; }
    public IReadOnlyList<string> DisciplinesWelcomed => _disciplinesWelcomed.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private PlaceCharacteristics() { }

    public static PlaceCharacteristics Create(TenantId tenantId) => new() { TenantId = tenantId };

    public void SetDisciplinesWelcomed(IReadOnlyList<string> validatedNames, string actor, DateTimeOffset now)
    {
        _disciplinesWelcomed.Clear();
        _disciplinesWelcomed.AddRange(validatedNames);
        _events.Add(new DisciplinesWelcomedUpdated(TenantId, validatedNames, actor, now));
    }
}
