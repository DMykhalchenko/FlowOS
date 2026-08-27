// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Privacy;

/// <summary>A domain event that carries personal data, and can say what and whose.</summary>
/// <remarks>
/// <para>Implemented on the event, in its own module, next to the fields it is describing — which is
/// the whole point. The alternative shape, one handler per event type registered in the composition
/// root, works equally well at runtime and fails differently at the keyboard: it accumulates every
/// module's event shape in one place outside those modules, and it makes "a new event needs a
/// projector" a fact you can only discover by already knowing it.</para>
///
/// <para>An event carrying personal data that does NOT implement this is a silent hole in every
/// export — the data is held and never reported. So the omission is caught structurally by an
/// architecture test, which allows an exception only where it is named with a reason.</para>
///
/// <para>Lives in <c>BuildingBlocks.Domain</c> beside <see cref="Events.IHasDomainEvents"/> and
/// <c>ITenantOwned</c>: a cross-cutting contract every module may implement, holding no business
/// logic of its own.</para>
/// </remarks>
public interface ICarriesPersonalData
{
    void Describe(IPersonalDataWriter writer);
}
